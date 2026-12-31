#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using FishNet;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;
using SS3D.Systems.Stamina;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:server-walking (Documents/architecture/systems/body-network.md Phase 4, P4.0, Decision
    /// 10): a client at a simulated round trip walks its body with real key presses on the station, and the server checks the
    /// walk it got against the one the owner made.
    /// <list type="bullet">
    /// <item><c>walking_latency oneWayMs</c>, both sides: FishNet's latency simulator on what this peer sends.</item>
    /// <item><c>walk_server_path label honest|cheat</c>, the client: asks the server for open floor, walks a fixed path,
    /// and writes what it saw (its root each frame and every reconcile's correction) to the shared result folder.
    /// <c>cheat</c> moves its own root 1.5 m in one frame, a root the server wouldn't reach.</item>
    /// <item><c>check_server_walk label honest|hole|held</c>, the host: places the walker, records the server's copy until
    /// the owner's file is in, and checks the two. <c>honest</c>: the server's walk follows the owner's and both come to
    /// rest at the same spot, with no correction a player could see; the server drained the run's stamina in its own step,
    /// and the owner's predicted exertion followed it (P4.3). <c>hole</c>: the server took the cheat (true before
    /// P4.2; the step fails when that changes, so the test is seen to see it). <c>held</c>: the server held the cheater
    /// back and the owner was corrected. <c>stall</c>: the owner froze 500 ms mid-run, and the server never held more of its
    /// inputs than <see cref="SS3D.Networking.NetworkSessionSubSystem.ServerInputQueueCap"/> (the report gives how far its
    /// copy trailed).</item>
    /// </list>
    /// The owner's corrections are counted the way the Phase 4 spike counted them: how far its root moved across each
    /// reconcile and replay. Before P4.2 nothing is predicted, so there are none.
    /// </summary>
    public static class ServerWalkingAutomation
    {
        /// <summary>The walker's aim pitch, all through: how the server knows which body walks (degrees).</summary>
        private const float WalkerPitch = -17f;
        /// <summary>
        /// A walker asks the server to place it with aim yaw this minus the way its W key walks (so at most this); 0 says it
        /// stands placed (degrees).
        /// </summary>
        private const float PlaceMeYaw = -1000f;
        /// <summary>The straight, clear line each path needs, with room for a stop's slide (metres).</summary>
        private const float ClearDistance = 5f;
        /// <summary>How far the cheat moves the root in one frame (metres).</summary>
        private const float CheatMetres = 1.5f;
        /// <summary>How long the server keeps recording after the owner is done: the round trip and the render delay (seconds).</summary>
        private const float SettleSeconds = 1.5f;
        /// <summary>The most the server's walk may stray from the owner's route (metres).</summary>
        private const float MaxPathGap = 0.05f;
        /// <summary>The most the two rest spots at the end may differ (metres).</summary>
        private const float MaxRestGap = 0.01f;
        /// <summary>A correction under this is noise, not one a player could see (metres; the spike's threshold).</summary>
        private const float VisibleCorrection = 0.01f;
        /// <summary>The most an honest walk's worst correction may be: what the drawn body's smoothing hides (metres).</summary>
        private const float MaxHonestCorrection = 0.05f;
        /// <summary>The least a held-back cheat must have pulled the owner back (metres).</summary>
        private const float MinCheatCorrection = 1f;
        /// <summary>How far from the placement the owner's first moved frame may be: a snap, not a frame of a slide (P4.6).</summary>
        private const float PlacementSnapMetres = 0.1f;
        /// <summary>The least exertion the honest walk's run must leave on the server (0.6 s of run drains about 0.06).</summary>
        private const float MinRunExertion = 0.02f;
        /// <summary>How far the owner's predicted exertion may sit from the server's at their peaks.</summary>
        private const float MaxExertionGap = 0.01f;

        /// <summary>
        /// How far short of the owner the server's reach origin may fall, lead included (P4.8; metres): 0.1–2.4 cm measured,
        /// 24–66 cm without the lead. A run's first ticks fall short, accelerating past the last step's velocity.
        /// </summary>
        private const float MaxReachShortfall = 0.15f;

        /// <summary>reach: how far along the walk the host puts the item, so the owner meets its reach edge at a full run (metres).</summary>
        private const float ReachItemMetres = 5.15f;

        /// <summary>
        /// reach: the owner asks for the pickup once the item is this far inside the hand's reach, measured from the shoulder
        /// (<see cref="Hand.ReachOrigin"/>) as the server measures it, just inside its edge.
        /// </summary>
        private const float ReachClickInsideMetres = 0.01f;

        /// <summary>
        /// reach: a click further inside the hand's reach than this didn't test the edge (a long frame skipped past it; a run
        /// covers ~13 cm a frame at 30 fps).
        /// </summary>
        private const float ReachClickFloorInsideMetres = 0.2f;

        /// <summary>One leg of a path: the keys held, whether to run, and for how long. No keys stands still.</summary>
        private readonly struct Leg
        {
            public readonly Key Key;
            public readonly bool Run;
            public readonly float Seconds;
            public readonly bool Cheat;
            public readonly int StallMs;

            public Leg(Key key, bool run, float seconds, bool cheat = false, int stallMs = 0)
            {
                Key = key;
                Run = run;
                Seconds = seconds;
                Cheat = cheat;
                StallMs = stallMs;
            }
        }

        /// <summary>Walk, run, stop, walk back (a reversal turns the body round in Peaceful), stop.</summary>
        private static readonly Leg[] HonestPath =
        {
            new(Key.W, false, 1.2f),
            new(Key.W, true, 0.6f),
            new(Key.None, false, 1f),
            new(Key.S, false, 1.6f),
            new(Key.None, false, 1f),
        };

        /// <summary>Walk, jump the root ahead in one frame, walk on, stop.</summary>
        private static readonly Leg[] CheatPath =
        {
            new(Key.W, false, 1f),
            new(Key.W, false, 0f, cheat: true),
            new(Key.W, false, 0.5f),
            new(Key.None, false, 1f),
        };

        /// <summary>Walks up and runs toward an item the host put along the line, reaching for it at the edge of range (P4.8).</summary>
        private static readonly Leg[] ReachPath =
        {
            new(Key.W, false, 1.2f),
            new(Key.W, true, 0.9f),
            new(Key.None, false, 1f),
        };

        /// <summary>
        /// Runs, freezes the client's main thread for half a second mid-run (a client hitch), runs on and stops. The server
        /// stands in for the missing inputs, then gets the client's catch-up ticks in one burst, past its queue cap
        /// (<see cref="SS3D.Networking.NetworkSessionSubSystem.ServerInputQueueCap"/>).
        /// </summary>
        private static readonly Leg[] StallPath =
        {
            new(Key.W, false, 0.6f),
            new(Key.W, true, 0.6f),
            new(Key.W, true, 0f, stallMs: 500),
            new(Key.W, true, 0.8f),
            new(Key.None, false, 1f),
        };

        private static readonly List<float> Corrections = new();
        private static Vector3 BeforeReconcile;
        private static Transform Measured;
        private static bool Subscribed;

        /// <summary>Also takes the steps of mppm:airlock-approach, mppm:wind-door and mppm:climb (<see cref="AirlockApproachAutomation"/>, <see cref="WindDoorAutomation"/>, <see cref="ClimbAutomation"/>), which run on its latency.</summary>
        public static bool Handles(string opcode) =>
            opcode is "walking_latency" or "walk_server_path" or "check_server_walk" || AirlockApproachAutomation.Handles(opcode) || WindDoorAutomation.Handles(opcode)
            || ClimbAutomation.Handles(opcode);

        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            _ when AirlockApproachAutomation.Handles(opcode) => AirlockApproachAutomation.Run(opcode, args, timeoutSeconds),
            _ when WindDoorAutomation.Handles(opcode) => WindDoorAutomation.Run(opcode, args, timeoutSeconds),
            _ when ClimbAutomation.Handles(opcode) => ClimbAutomation.Run(opcode, args, timeoutSeconds),
            "walking_latency" => SetLatency(int.Parse(args[0], CultureInfo.InvariantCulture)),
            "walk_server_path" => Walk(args[0], args[1], timeoutSeconds),
            "check_server_walk" => Check(args[0], args[1], timeoutSeconds),
            _ => throw new InvalidOperationException($"ServerWalkingAutomation has no step {opcode}"),
        };

        private static IEnumerator SetLatency(int oneWayMs)
        {
            FishNet.Managing.Transporting.LatencySimulator simulator = InstanceFinder.TransportManager.LatencySimulator;
            simulator.SetLatency(oneWayMs);
            simulator.SetPacketLoss(0f);
            simulator.SetEnabled(oneWayMs > 0);
            Debug.Log($"[server-walking] latency simulator: {oneWayMs} ms each way from this peer");
            yield break;
        }

        private static string OwnerFile(string label) => Path.Combine(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, $"server-walking-{label}-owner.csv");

        private static string ServerFile(string label) => Path.Combine(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, $"server-walking-{label}-server.csv");

        /// <summary>Client: holds the camera still (the keys walk along it), then walks <paramref name="mode"/>'s path.</summary>
        private static IEnumerator Walk(string label, string mode, float timeoutSeconds)
        {
            Leg[] path = mode switch
            {
                "honest" => HonestPath,
                "cheat" => CheatPath,
                "reach" => ReachPath,
                "stall" => StallPath,
                _ => throw new ArgumentException($"walk_server_path: no path {mode}"),
            };

            CameraFollow follow = SubSystems.Get<CameraSubSystem>().PlayerCamera is { } camera ? camera.GetComponent<CameraFollow>() : null;
            bool wasEnabled = follow != null && follow.enabled;
            if (follow != null)
            {
                follow.enabled = false;
            }

            try
            {
                yield return WalkWithStillCamera(label, path, timeoutSeconds, mode == "reach" ? new ReachClick() : null);
            }
            finally
            {
                if (follow != null)
                {
                    follow.enabled = wasEnabled;
                }
            }
        }

        private static IEnumerator WalkWithStillCamera(string label, Leg[] path, float timeoutSeconds, ReachClick reach)
        {
            Entity own = OwnBody();
            HumanoidBodyStateMachine body = own.GetComponent<HumanoidBodyStateMachine>();
            HumanoidController controller = own.GetComponent<HumanoidController>();
            StaminaController stamina = own.GetComponentInChildren<StaminaController>();
            float exertion = 0f;
            float keyYaw = WalkLineFinder.KeyYaw();
            Vector3 forward = Quaternion.Euler(0f, keyYaw, 0f) * Vector3.forward;

            // The first reconcile after the spawn can still move the body: start from where it rests.
            float start = Time.time;
            Vector3 before = own.transform.position;
            float stillSince = Time.time;
            while (Time.time - stillSince < 0.5f)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"walk_server_path {label}: the walker never stood still");
                }

                yield return null;
                if (Flat(own.transform.position - before).magnitude > 0.01f)
                {
                    (before, stillSince) = (own.transform.position, Time.time);
                }
            }

            // The server has the whole map, so it picks open floor along the W key and puts the body there.
            body.SubmitAim(PlaceMeYaw - keyYaw, WalkerPitch);
            while (Flat(own.transform.position - before).magnitude < 0.5f)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"walk_server_path {label}: the server never placed the walker");
                }

                // At the frame's end the root is the drawn one; in Update a ticked frame shows the stepped pose.
                yield return new WaitForEndOfFrame();
            }

            // P4.6: the owner snaps to a server teleport. Eased, the first frame away from the old spot sits on the way across.
            Vector3 firstMoved = own.transform.position;
            body.SubmitAim(0f, WalkerPitch);
            yield return new WaitForSeconds(1f);
            float snapGap = Flat(own.transform.position - firstMoved).magnitude;
            Debug.Log($"[server-walking] {label}: placed at {own.transform.position}, walks along {keyYaw:F0}, first frame {snapGap * 100f:F1} cm off it");
            if (snapGap > PlacementSnapMetres)
            {
                throw new InvalidOperationException(
                    $"walk_server_path {label}: the owner drew {firstMoved} on its way to the placement {own.transform.position}, not a snap");
            }

            WatchReconciles(own.transform);
            List<ServerWalkingCheck.Sample> samples = new();
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                foreach (Leg leg in path)
                {
                    if (leg.Cheat)
                    {
                        // A hacked client: the root goes where no step would take it.
                        own.GetComponent<CharacterController>().Move(forward * CheatMetres);
                        Debug.Log($"[server-walking] {label}: cheated the root to {own.transform.position}");
                        continue;
                    }

                    if (leg.StallMs > 0)
                    {
                        // A client hitch: nothing runs, then the next frame runs every missed tick.
                        System.Threading.Thread.Sleep(leg.StallMs);
                        Debug.Log($"[server-walking] {label}: froze the client for {leg.StallMs} ms");
                        continue;
                    }

                    if (leg.Run != controller.IsRunning)
                    {
                        // Caps Lock toggles the run: a press, then a release.
                        Press(keyboard, leg.Key, Key.CapsLock);
                        yield return null;
                        samples.Add(new ServerWalkingCheck.Sample(Time.time, own.transform.position, InstanceFinder.TimeManager.LocalTick));
                    }

                    Press(keyboard, leg.Key);
                    float until = Time.time + leg.Seconds;
                    while (Time.time < until)
                    {
                        yield return null;
                        samples.Add(new ServerWalkingCheck.Sample(Time.time, own.transform.position, InstanceFinder.TimeManager.LocalTick));
                        exertion = Mathf.Max(exertion, stamina.StepExertionPenalty);
                        reach?.Frame(own, forward, controller.IsRunning);
                    }
                }
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
                Measured = null;
            }

            if (reach != null)
            {
                yield return reach.Finish(label);
                yield break;
            }

            Vector3 rest = own.transform.position;
            Debug.Log($"[server-walking] {label}: owner done, {samples.Count} frames, rests at {rest}, {Report()}");
            WriteOwner(label, samples, rest, exertion);
        }

        private static void Press(Keyboard keyboard, params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys.Where(k => k != Key.None).ToArray()));
        }

        /// <summary>Owner: from now, counts how far each reconcile and replay moves <paramref name="root"/>.</summary>
        private static void WatchReconciles(Transform root)
        {
            Corrections.Clear();
            Measured = root;
            if (Subscribed || InstanceFinder.PredictionManager == null)
            {
                return;
            }

            Subscribed = true;
            InstanceFinder.PredictionManager.OnPreReconcile += (_, _) =>
            {
                if (Measured != null)
                {
                    BeforeReconcile = Measured.position;
                }
            };
            InstanceFinder.PredictionManager.OnPostReconcile += (_, _) =>
            {
                if (Measured != null)
                {
                    Corrections.Add(Vector3.Distance(BeforeReconcile, Measured.position));
                }
            };
        }

        private static string Report()
        {
            int visible = Corrections.Count(c => c >= VisibleCorrection);
            return FormattableString.Invariant(
                $"{Corrections.Count} reconciles, {visible} moved it ≥1 cm, worst {(Corrections.Count > 0 ? Corrections.Max() : 0f) * 100f:F1} cm");
        }

        /// <summary>The owner's file: a header with the corrections and the rest spot, then the root each frame.</summary>
        private static void WriteOwner(string label, List<ServerWalkingCheck.Sample> samples, Vector3 rest, float exertion)
        {
            StringBuilder csv = new();
            int visible = Corrections.Count(c => c >= VisibleCorrection);
            float worst = Corrections.Count > 0 ? Corrections.Max() : 0f;
            csv.Append(FormattableString.Invariant($"# reconciles={Corrections.Count} visible={visible} worst={worst:F4} rest={rest.x:F4},{rest.y:F4},{rest.z:F4} exertion={exertion:F4}\n"));
            AppendSamples(csv, samples);
            string path = OwnerFile(label);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // Written whole, then moved in: the host waits for the file and must never read half of one.
            File.WriteAllText(path + ".part", csv.ToString());
            File.Move(path + ".part", path);
        }

        private static void AppendSamples(StringBuilder csv, List<ServerWalkingCheck.Sample> samples)
        {
            foreach (ServerWalkingCheck.Sample s in samples)
            {
                csv.Append(FormattableString.Invariant($"{s.Time:F4},{s.Position.x:F4},{s.Position.y:F4},{s.Position.z:F4},{s.OwnerTick}\n"));
            }
        }

        /// <summary>
        /// Host: once the walker asks, places it on open floor along its W key, records the server's copy each frame until
        /// the owner's file is in and the last of the walk has arrived, then checks the two.
        /// </summary>
        private static IEnumerator Check(string label, string expect, float timeoutSeconds)
        {
            if (expect is not ("honest" or "hole" or "held" or "reach" or "stall"))
            {
                throw new ArgumentException($"check_server_walk: no expectation {expect}");
            }

            float start = Time.time;
            HumanoidBodyStateMachine walker = null;
            while (walker == null || walker.AimYaw > PlaceMeYaw + 1f)
            {
                walker = FindWalker();
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"check_server_walk {label}: no walker asked to be placed");
                }

                yield return null;
            }

            Entity body = walker.GetComponent<Entity>();
            float keyYaw = PlaceMeYaw - walker.AimYaw;
            if (!WalkLineFinder.TryFindWalk(body, keyYaw, ClearDistance, out Vector3 spot, out float yaw, out string rejected))
            {
                throw new InvalidOperationException(
                    $"check_server_walk {label}: no open {ClearDistance} m straight line with floor within {WalkLineFinder.SearchRadius} m of {body.transform.position} ({rejected})");
            }

            Debug.Log($"[server-walking] {label}: server places the walker at {spot}, facing {yaw}");
            BodyMover.ServerTeleport(walker.gameObject, spot, Quaternion.Euler(0f, yaw, 0f));
            while (Mathf.Abs(walker.AimYaw) > 0.01f)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"check_server_walk {label}: the walker never stood ready");
                }

                yield return null;
            }

            yield return new WaitForSeconds(0.5f);
            if (expect == "reach")
            {
                // A job can spawn with something in hand, and a full hand has no pickup to refuse.
                foreach (Item held in body.GetComponent<Hands>().HandContainers.SelectMany(hand => hand.Items).ToList())
                {
                    held.Delete();
                }

                yield return CheckReach(label, spot, yaw, start, timeoutSeconds);
                yield break;
            }

            Transform root = walker.transform;
            StaminaController stamina = walker.GetComponentInChildren<StaminaController>();
            HumanoidLivingController living = walker.GetComponent<HumanoidLivingController>();
            long maxQueued = 0;
            float exertion = 0f;
            List<ServerWalkingCheck.Sample> server = new();
            List<ServerWalkingCheck.Sample> led = new();
            string ownerFile = OwnerFile(label);
            float doneAt = -1f;
            while (doneAt < 0f || Time.time - doneAt < SettleSeconds)
            {
                yield return null;
                // The owner's tick its newest packet carried, and the root an interaction it sent would be range-checked with.
                server.Add(new ServerWalkingCheck.Sample(Time.time, root.position, walker.Owner.PacketTick.LastRemoteTick));
                led.Add(new ServerWalkingCheck.Sample(Time.time, root.position + ReachLead.ServerLeadFor(walker), walker.Owner.PacketTick.LastRemoteTick));
                exertion = Mathf.Max(exertion, stamina.ExertionPenalty);
                maxQueued = Math.Max(maxQueued, ReachLead.QueuedInputs(living));
                if (doneAt < 0f && File.Exists(ownerFile))
                {
                    doneAt = Time.time;
                }

                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"check_server_walk {label}: the owner never finished its walk");
                }
            }

            WriteServer(label, server);
            WriteServer(label + "-led", led);
            ReadOwner(ownerFile, out List<ServerWalkingCheck.Sample> owner, out OwnerSummary summary);
            float runSpeed = living.RunSpeed;
            float reach = ServerWalkingCheck.HonestReach(runSpeed);
            float jump = ServerWalkingCheck.FurthestIn(server, ServerWalkingCheck.JumpWindowSeconds);
            float pathGap = ServerWalkingCheck.WorstPathGap(owner, server);
            float restGap = Vector3.Distance(Flat(summary.Rest), Flat(server[^1].Position));
            (float lagWorst, float lagMean, int lagCount) = ServerWalkingCheck.RangeLag(owner, server);
            (float ledWorst, float ledMean, _) = ServerWalkingCheck.RangeLag(owner, led);
            float rawShort = ServerWalkingCheck.WorstShortfall(owner, server);
            float ledShort = ServerWalkingCheck.WorstShortfall(owner, led);
            string report = FormattableString.Invariant(
                $"{label} ({expect}): server {server.Count} frames, owner {owner.Count}; furthest in {ServerWalkingCheck.JumpWindowSeconds} s {jump:F2} m (honest reach {reach:F2} m); ")
                + FormattableString.Invariant($"route gap {pathGap * 100f:F1} cm; rest gap {restGap * 100f:F2} cm; owner {summary.Reconciles} reconciles, {summary.Visible} ≥1 cm, worst {summary.Worst * 100f:F1} cm; ")
                + FormattableString.Invariant($"peak exertion server {exertion:F3}, owner {summary.Exertion:F3}; ")
                + FormattableString.Invariant($"range lag worst {lagWorst * 100f:F1} cm, mean {lagMean * 100f:F1} cm over {lagCount} frames, ")
                + FormattableString.Invariant($"with the reach lead worst {ledWorst * 100f:F1} cm, mean {ledMean * 100f:F1} cm; ")
                + FormattableString.Invariant($"reach shortfall {rawShort * 100f:F1} cm, with the lead {ledShort * 100f:F1} cm; ")
                + FormattableString.Invariant($"most inputs queued {maxQueued}");
            TestSignal.Emit(null, "ServerWalkingMeasured", report);

            List<string> failed = new();
            switch (expect)
            {
                case "honest":
                    if (jump > reach)
                    {
                        failed.Add("an honest walk moved further than a run can");
                    }

                    if (pathGap > MaxPathGap)
                    {
                        failed.Add("the server's walk strayed from the owner's");
                    }

                    if (restGap > MaxRestGap)
                    {
                        failed.Add("the two came to rest apart");
                    }

                    if (summary.Worst > MaxHonestCorrection)
                    {
                        failed.Add("the owner saw a correction bigger than smoothing hides");
                    }

                    if (exertion < MinRunExertion)
                    {
                        failed.Add("the server's step didn't drain the run");
                    }

                    if (Mathf.Abs(summary.Exertion - exertion) > MaxExertionGap)
                    {
                        failed.Add("the owner's predicted exertion strayed from the server's");
                    }

                    if (ledShort > MaxReachShortfall)
                    {
                        failed.Add("the server's reach origin, lead included, fell short of where the owner was when it asked");
                    }

                    break;
                case "hole":
                    if (jump <= reach)
                    {
                        failed.Add("the server no longer takes the cheat: if P4.2 has landed, expect held instead of hole");
                    }

                    break;
                case "held":
                    if (jump > reach)
                    {
                        failed.Add("the server took a root no step reaches");
                    }

                    if (summary.Worst < MinCheatCorrection)
                    {
                        failed.Add("the owner was never pulled back");
                    }

                    break;
                case "stall":
                    // The packet tick can lead the stepped input by one more than the queue holds.
                    if (maxQueued > SS3D.Networking.NetworkSessionSubSystem.ServerInputQueueCap + 1)
                    {
                        failed.Add("the server held more of the owner's inputs than its queue cap");
                    }

                    break;
            }

            if (failed.Count > 0)
            {
                throw new InvalidOperationException($"server walking: {string.Join("; ", failed)}. {report}");
            }
        }

        /// <summary>
        /// Host, reach: puts an item on the walk line, then waits for the owner's verdict. The server runs the pickup's range
        /// check against a body it draws behind the running owner, so without <see cref="ReachLead"/> it refuses.
        /// </summary>
        private static IEnumerator CheckReach(string label, Vector3 spot, float yaw, float start, float timeoutSeconds)
        {
            Vector3 along = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.Wrench, spot + (along * ReachItemMetres) + (Vector3.up * 0.2f), yaw);
            Debug.Log($"[server-walking] {label}: item {item.name} at {item.transform.position}");
            string ownerFile = OwnerFile(label);
            while (!File.Exists(ownerFile))
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"check_server_walk {label}: the owner never reported its reach");
                }

                yield return null;
            }

            string verdict = File.ReadAllText(ownerFile).Trim();
            TestSignal.Emit(null, "ServerWalkingReach", verdict);
            if (!verdict.StartsWith("picked=1", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"server walking: the server refused a running owner's reach at the edge of range. {verdict}");
            }
        }

        /// <summary>Owner, reach: asks to pick the item up once, as its shoulder comes just within the hand's reach at a run.</summary>
        private sealed class ReachClick
        {
            private Item _item;
            private Entity _body;
            private float _distance = -1f;
            private float _edge;
            private float _speed;
            private string _refusal;

            public void Frame(Entity body, Vector3 forward, bool running)
            {
                if (_body == null)
                {
                    // The host put the item down along the walk line from where the walk starts.
                    _body = body;
                    _item = Physics.OverlapSphere(body.transform.position + (forward * ReachItemMetres), 1f, Physics.AllLayers, QueryTriggerInteraction.Ignore)
                        .Select(c => c.GetComponentInParent<Item>())
                        .FirstOrDefault(i => i != null && !i.IsInContainer());
                }

                Hand hand = body.GetComponent<Hands>().SelectedHand;
                if (_item == null || _distance >= 0f || !running || hand == null)
                {
                    return;
                }

                // A pickup reaches as far as the hand does from the shoulder, the origin the server checks too.
                _edge = hand.GetInteractionRange().Horizontal;
                float distance = Flat(_item.transform.position - hand.ReachOrigin).magnitude;
                if (distance > _edge - ReachClickInsideMetres)
                {
                    return;
                }

                _distance = distance;
                _speed = body.GetComponent<HumanoidLivingController>().StepVelocity.magnitude;
#if UNITY_EDITOR
                _refusal = body.GetComponent<InteractionController>().RunInteractionForTesting(_item.gameObject, _item.transform.position, "PickupInteraction", IntentType.Help);
#else
                _refusal = "RunInteractionForTesting is editor-only";
#endif
            }

            /// <summary>Waits for the server's answer and writes the verdict for the host.</summary>
            public IEnumerator Finish(string label)
            {
                float until = Time.time + 2f;
                while (_item != null && !_item.IsInContainer() && Time.time < until)
                {
                    yield return null;
                }

                bool picked = _item != null && _item.IsInContainer();
                float runSpeed = _body != null ? _body.GetComponent<HumanoidLivingController>().RunSpeed : 0f;
                string verdict = FormattableString.Invariant(
                    $"picked={(picked ? 1 : 0)} shoulderDistance={_distance:F3} edge={_edge:F3} speed={_speed:F2} runSpeed={runSpeed:F2} refusal={_refusal ?? "none"}");
                if (_item == null)
                {
                    verdict = "picked=0 no item found along the walk";
                }
                else if (_distance < _edge - ReachClickFloorInsideMetres)
                {
                    verdict = $"picked=0 never clicked at the edge of reach ({verdict})";
                }
                else if (_speed < runSpeed * 0.75f)
                {
                    verdict = $"picked=0 not running when it clicked ({verdict})";
                }

                Debug.Log($"[server-walking] {label}: {verdict}");
                string path = OwnerFile(label);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path + ".part", verdict);
                File.Move(path + ".part", path);
            }
        }

        private struct OwnerSummary
        {
            public int Reconciles;
            public int Visible;
            public float Worst;
            public Vector3 Rest;
            public float Exertion;
        }

        private static void ReadOwner(string file, out List<ServerWalkingCheck.Sample> samples, out OwnerSummary summary)
        {
            samples = new List<ServerWalkingCheck.Sample>();
            summary = default;
            foreach (string line in File.ReadAllLines(file))
            {
                if (line.StartsWith("#"))
                {
                    foreach (string pair in line.TrimStart('#', ' ').Split(' '))
                    {
                        string[] kv = pair.Split('=');
                        switch (kv[0])
                        {
                            case "reconciles": summary.Reconciles = int.Parse(kv[1], CultureInfo.InvariantCulture); break;
                            case "visible": summary.Visible = int.Parse(kv[1], CultureInfo.InvariantCulture); break;
                            case "worst": summary.Worst = float.Parse(kv[1], CultureInfo.InvariantCulture); break;
                            case "rest": summary.Rest = ParseVector(kv[1].Split(','), 0); break;
                            case "exertion": summary.Exertion = float.Parse(kv[1], CultureInfo.InvariantCulture); break;
                        }
                    }

                    continue;
                }

                string[] cells = line.Split(',');
                if (cells.Length >= 4)
                {
                    uint tick = cells.Length > 4 ? uint.Parse(cells[4], CultureInfo.InvariantCulture) : 0;
                    samples.Add(new ServerWalkingCheck.Sample(float.Parse(cells[0], CultureInfo.InvariantCulture), ParseVector(cells, 1), tick));
                }
            }
        }

        private static Vector3 ParseVector(string[] cells, int from) => new(
            float.Parse(cells[from], CultureInfo.InvariantCulture),
            float.Parse(cells[from + 1], CultureInfo.InvariantCulture),
            float.Parse(cells[from + 2], CultureInfo.InvariantCulture));

        /// <summary>Keeps the server's copy beside the owner's, for reading a red run.</summary>
        private static void WriteServer(string label, List<ServerWalkingCheck.Sample> samples)
        {
            StringBuilder csv = new();
            AppendSamples(csv, samples);
            File.WriteAllText(ServerFile(label), csv.ToString());
        }

        private static HumanoidBodyStateMachine FindWalker()
        {
            foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (player != null && player.TryGetComponent(out HumanoidBodyStateMachine body) && Mathf.Abs(body.AimPitch - WalkerPitch) < 0.5f)
                {
                    return body;
                }
            }

            return null;
        }

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
            {
                throw new InvalidOperationException("No owned body");
            }

            return entity;
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
