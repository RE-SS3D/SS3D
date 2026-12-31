using FishNet;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Screens;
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
    /// Automation steps for mppm:airlock-approach: a client at a simulated round trip runs at a closed airlock, and the
    /// door must open on its screen before it gets there (<see cref="AirlockApproachLead"/>).
    /// <list type="bullet">
    /// <item><c>run_at_airlock label</c>, the client: asks the server to put it before a door, turns its camera so W runs
    /// straight at the door, runs through, and writes what it saw each frame to the shared result folder.</item>
    /// <item><c>check_airlock_approach label lead|nolead</c>, the host: picks a closed, powered, unrestricted standard
    /// airlock with a clear straight run through it, places the walker <see cref="StartMetres"/> before it, and reads the
    /// client's file. <c>lead</c>: the door opened on the client before the client reached its leaves but no more than
    /// <see cref="MaxOpenAhead"/> before its plane, and no correction snapped it (a frame's step over
    /// <see cref="MaxFrameStep"/>). <c>nolead</c> turns the lead off on the server for the run and expects the client to reach the
    /// leaves before the door opens, so the test is seen to see the late open.</item>
    /// </list>
    /// Run <c>walking_latency</c> on both sides first.
    /// </summary>
    public static class AirlockApproachAutomation
    {
        /// <summary>The walker's aim pitch, all through: how the server knows which body runs (degrees).</summary>
        private const float WalkerPitch = -23f;

        /// <summary>The walker asks to be placed at a door with this aim yaw (degrees).</summary>
        private const float PlaceMeYaw = -1000f;

        /// <summary>How far before the door's plane the walker starts: room to reach a full run (metres).</summary>
        private const float StartMetres = 9f;

        /// <summary>Run-ups tried, longest first: the longer one reaches a full run sooner before the door (metres).</summary>
        private static readonly float[] RunUps = { StartMetres, 7f, 5.5f };

        /// <summary>How much straight floor the run needs past the door (metres).</summary>
        private const float PastMetres = 2f;

        /// <summary>How long the client holds W with the run on (seconds): through the door and a little past it.</summary>
        private const float RunSeconds = 3.2f;

        /// <summary>How far the host looks for a door from where the walker stands (metres).</summary>
        private const float SearchMetres = 60f;

        /// <summary>How far the leaves must have slid apart (summed) before a 0.5 m wide body fits through (metres).</summary>
        private const float ClearOpening = 0.6f;

        /// <summary>Under this, the leaves count as shut (metres).</summary>
        private const float ShutOpening = 0.02f;

        /// <summary>A little over a full run (m/s): what a frame's own length explains of its step, so a slow frame is no snap.</summary>
        private const float RunningSpeed = 4.5f;

        /// <summary>The most the client's root may move in one frame beyond its run: more is a correction snapping it, the bump's symptom (metres).</summary>
        private const float MaxFrameStep = 0.2f;

        /// <summary>The furthest before its plane the door may open on the client's screen: about where it opens for a host, plus slack (metres).</summary>
        private const float MaxOpenAhead = 2.2f;

        /// <summary>Slack on the leaf face: a body stopped by the leaves rests this close to it (metres).</summary>
        private const float ContactSlack = 0.03f;

        private readonly struct Frame
        {
            public readonly float Time;
            public readonly float Along;
            public readonly bool Open;
            public readonly float Opening;

            public Frame(float time, float along, bool open, float opening)
            {
                Time = time;
                Along = along;
                Open = open;
                Opening = opening;
            }
        }

        public static bool Handles(string opcode) => opcode is "run_at_airlock" or "check_airlock_approach";

        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "run_at_airlock" => RunAt(args[0], timeoutSeconds),
            "check_airlock_approach" => Check(args[0], args[1], timeoutSeconds),
            _ => throw new InvalidOperationException($"AirlockApproachAutomation has no step {opcode}"),
        };

        private static string ResultFile(string label) =>
            Path.Combine(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, $"airlock-approach-{label}.csv");

        /// <summary>Client: asks to be placed, aims the run at the nearest door, and runs through it.</summary>
        private static IEnumerator RunAt(string label, float timeoutSeconds)
        {
            Entity own = OwnBody();
            HumanoidBodyStateMachine body = own.GetComponent<HumanoidBodyStateMachine>();
            HumanoidController controller = own.GetComponent<HumanoidController>();
            Actor camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            CameraFollow follow = camera != null ? camera.GetComponent<CameraFollow>() : null;
            bool wasFollowing = follow != null && follow.enabled;
            if (follow != null)
            {
                follow.enabled = false;
            }

            Keyboard keyboard = null;
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            try
            {
                // The first reconcile after the spawn can still move the body: start from where it rests.
                float start = Time.time;
                Vector3 before = own.transform.position;
                float stillSince = Time.time;
                while (Time.time - stillSince < 0.5f)
                {
                    if (Time.time - start > timeoutSeconds)
                    {
                        throw new TimeoutException($"run_at_airlock {label}: the walker never stood still");
                    }

                    yield return null;
                    if (Flat(own.transform.position - before).magnitude > 0.01f)
                    {
                        (before, stillSince) = (own.transform.position, Time.time);
                    }
                }

                body.SubmitAim(PlaceMeYaw, WalkerPitch);
                while (Flat(own.transform.position - before).magnitude < 0.5f)
                {
                    if (Time.time - start > timeoutSeconds)
                    {
                        throw new TimeoutException($"run_at_airlock {label}: the server never placed the walker");
                    }

                    yield return new WaitForEndOfFrame();
                }

                body.SubmitAim(0f, WalkerPitch);
                yield return new WaitForSeconds(1f);

                AirLockOpener door = DoorAhead(own.transform, 2f * StartMetres);
                if (door == null)
                {
                    throw new InvalidOperationException($"run_at_airlock {label}: no airlock near {own.transform.position}");
                }

                Vector3 normal = Flat(door.transform.forward).normalized;
                Vector3 dir = Vector3.Dot(door.transform.position - own.transform.position, normal) >= 0f ? normal : -normal;
                Vector3 euler = camera.Rotation.eulerAngles;
                camera.Rotation = Quaternion.Euler(euler.x, Quaternion.LookRotation(dir).eulerAngles.y, 0f);
                yield return null;

                LeafGauge leaves = new(door);
                float face = leaves.HalfDepth + own.GetComponent<CharacterController>().radius;
                Debug.Log(FormattableString.Invariant(
                    $"[airlock-approach] {label}: door {door.name} at {door.transform.position}, run along {dir}, leaf face {face:F2} m from its plane"));

                List<Frame> frames = new();
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>();
                if (!controller.IsRunning)
                {
                    // Caps Lock toggles the run: a press, then a release.
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.CapsLock));
                    yield return null;
                }

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                float until = Time.time + RunSeconds;
                while (Time.time < until)
                {
                    yield return new WaitForEndOfFrame();
                    float along = Vector3.Dot(own.transform.position - door.transform.position, dir);
                    frames.Add(new Frame(Time.time, along, door.IsOpen, leaves.Opening()));
                }

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.CapsLock));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                WriteResult(label, face, frames);
            }
            finally
            {
                if (keyboard != null)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    InputSystem.RemoveDevice(keyboard);
                }

                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
                if (follow != null)
                {
                    follow.enabled = wasFollowing;
                }
            }
        }

        private static void WriteResult(string label, float face, List<Frame> frames)
        {
            StringBuilder csv = new();
            csv.Append(FormattableString.Invariant($"# face={face:F4}\n"));
            foreach (Frame f in frames)
            {
                csv.Append(FormattableString.Invariant($"{f.Time:F4},{f.Along:F4},{(f.Open ? 1 : 0)},{f.Opening:F4}\n"));
            }

            string path = ResultFile(label);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // Written whole, then moved in: the host waits for the file and must never read half of one.
            File.WriteAllText(path + ".part", csv.ToString());
            File.Move(path + ".part", path);
        }

        /// <summary>Host: places the walker before a closed door and checks what the client saw as it ran through.</summary>
        private static IEnumerator Check(string label, string expect, float timeoutSeconds)
        {
            if (expect is not ("lead" or "nolead"))
            {
                throw new ArgumentException($"check_airlock_approach: no expectation {expect}");
            }

            string file = ResultFile(label);
            if (File.Exists(file))
            {
                File.Delete(file);
            }

            float start = Time.time;
            HumanoidBodyStateMachine walker = null;
            while (walker == null || walker.AimYaw > PlaceMeYaw + 1f)
            {
                walker = FindWalker();
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"check_airlock_approach {label}: no walker asked to be placed");
                }

                yield return null;
            }

            Entity body = walker.GetComponent<Entity>();
            if (!TryFindDoor(body, out AirLockOpener door, out Vector3 spot, out Vector3 dir, out string rejected))
            {
                throw new InvalidOperationException($"check_airlock_approach {label}: no door to run at within {SearchMetres} m ({rejected})");
            }

            while (door.IsOpen || door.PanelsInMotion)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"check_airlock_approach {label}: {door.name} never closed");
                }

                yield return null;
            }

            AirlockApproachLead.SuppressedForTests = expect == "nolead";
            try
            {
                Debug.Log($"[airlock-approach] {label}: server places the walker at {spot} before {door.name} at {door.transform.position}, lead {(expect == "lead" ? "on" : "off")}");
                BodyMover.ServerTeleport(walker.gameObject, spot, Quaternion.LookRotation(dir));
                float openedAt = -1f;
                float placed = Time.time;
                while (!File.Exists(file))
                {
                    if (openedAt < 0f && door.IsOpen)
                    {
                        openedAt = Time.time - placed;
                    }

                    if (Time.time - start > timeoutSeconds)
                    {
                        throw new TimeoutException($"check_airlock_approach {label}: the client's file never came");
                    }

                    yield return null;
                }

                Debug.Log(FormattableString.Invariant($"[airlock-approach] {label}: server opened the door {openedAt:F2} s after the placement"));
            }
            finally
            {
                AirlockApproachLead.SuppressedForTests = false;
            }

            Judge(label, expect, File.ReadAllLines(file));
        }

        /// <summary>Reads the client's frames: where it was when the door opened on its screen and whether it met the leaves.</summary>
        private static void Judge(string label, string expect, string[] lines)
        {
            float face = float.Parse(lines[0].Split('=')[1], CultureInfo.InvariantCulture);
            List<Frame> frames = lines.Skip(1).Where(l => l.Length > 0).Select(l =>
            {
                string[] c = l.Split(',');
                return new Frame(float.Parse(c[0], CultureInfo.InvariantCulture), float.Parse(c[1], CultureInfo.InvariantCulture),
                    c[2] == "1", float.Parse(c[3], CultureInfo.InvariantCulture));
            }).ToList();

            if (frames.Count == 0)
            {
                throw new InvalidOperationException($"check_airlock_approach {label}: the client recorded nothing");
            }

            int openFrame = frames.FindIndex(f => f.Open);
            float openAlong = openFrame >= 0 ? frames[openFrame].Along : float.NaN;
            bool AtFace(Frame f) => f.Along >= -face - ContactSlack && f.Along <= 0f;
            bool shutHit = frames.Any(f => AtFace(f) && f.Opening < ShutOpening);
            List<Frame> partly = frames.Where(f => AtFace(f) && f.Opening < ClearOpening).ToList();
            float partlyStall = partly.Count > 1 ? partly[^1].Time - partly[0].Time : 0f;
            float worstJump = 0f;
            for (int i = 1; i < frames.Count; i++)
            {
                worstJump = Mathf.Max(worstJump, Mathf.Abs(frames[i].Along - frames[i - 1].Along) - RunningSpeed * (frames[i].Time - frames[i - 1].Time));
            }

            bool passed = frames[^1].Along > 0.5f;
            string opened = openFrame >= 0 ? FormattableString.Invariant($"{-openAlong:F2} m before its plane") : "never";
            string summary = FormattableString.Invariant(
                $"door opened on the client {opened} (leaf face {face:F2} m), touched the leaves shut: {shutHit}, at the face while they slid: {partlyStall:F2} s, worst frame step beyond the run {worstJump * 100f:F0} cm, ended {frames[^1].Along:F2} m past the plane");
            Debug.Log($"[airlock-approach] {label} ({expect}): {summary}");

            bool openedFirst = openFrame >= 0 && openAlong < -face - ContactSlack;
            if (!passed)
            {
                throw new InvalidOperationException($"check_airlock_approach {label}: the client never got through: {summary}");
            }

            // Touching them is fine: they hold still for the first 0.17 s of the slide, and a host running at one waits too.
            if (expect == "lead" && (!openedFirst || worstJump > MaxFrameStep))
            {
                throw new InvalidOperationException($"check_airlock_approach {label}: the client met the door shut: {summary}");
            }

            if (expect == "lead" && openAlong < -MaxOpenAhead)
            {
                throw new InvalidOperationException($"check_airlock_approach {label}: the door opened too early: {summary}");
            }

            if (expect == "nolead" && openedFirst)
            {
                throw new InvalidOperationException($"check_airlock_approach {label}: without the lead the client should have reached the leaves before the door opened: {summary}");
            }
        }

        /// <summary>
        /// Host: the nearest closed, powered, unbolted, unwelded standard airlock the walker may open, with a straight run of
        /// <see cref="StartMetres"/> up to it and <see cref="PastMetres"/> beyond, on either side.
        /// </summary>
        private static bool TryFindDoor(Entity walker, out AirLockOpener door, out Vector3 spot, out Vector3 dir, out string rejected)
        {
            int far = 0, state = 0, access = 0, line = 0;
            Vector3 from = walker.transform.position;
            walker.TryGetHumanInventory(out HumanInventory inventory);
            IEnumerable<AirLockOpener> doors = DoorsNear(from, SearchMetres);
            foreach (AirLockOpener candidate in doors)
            {
                if (Flat(candidate.transform.position - from).magnitude > SearchMetres)
                {
                    far++;
                    continue;
                }

                if (!candidate.OpensOnApproach || !candidate.IsPowered || candidate.IsBolted || candidate.IsWelded || !IsStandard(candidate))
                {
                    state++;
                    continue;
                }

                AirLockAccessGate gate = candidate.GetComponent<AirLockAccessGate>();
                if (gate != null && (inventory == null || !gate.TryAuthorizeInventory(inventory, out _)))
                {
                    access++;
                    continue;
                }

                Vector3 normal = Flat(candidate.transform.forward).normalized;
                foreach (float run in RunUps)
                {
                    foreach (Vector3 way in new[] { normal, -normal })
                    {
                        Vector3 approach = candidate.transform.position - way * run;
                        Vector3 beyond = candidate.transform.position + way * 1.2f;
                        bool before = WalkLineFinder.LineOpen(walker, approach, way, run - 1.2f);
                        bool after = before && WalkLineFinder.LineOpen(walker, beyond, way, PastMetres);
                        if (after)
                        {
                            door = candidate;
                            spot = approach;
                            dir = way;
                            rejected = null;
                            return true;
                        }

                        Debug.Log(FormattableString.Invariant(
                            $"[airlock-approach] {candidate.name} at {candidate.transform.position}: {run} m run along {way} {(before ? "blocked past the door" : "blocked before it")}"));
                    }
                }

                line++;
            }

            door = null;
            spot = default;
            dir = default;
            rejected = $"too far {far}, not a working standard door {state}, no access {access}, no clear run {line}";
            return false;
        }

        /// <summary>A standard single airlock: its leaves are the ones <see cref="AirlockApproachLead.LeavesClearSeconds"/> was measured on.</summary>
        private static bool IsStandard(AirLockOpener door)
        {
            Animator animator = door.GetComponentInChildren<Animator>();
            return animator != null && animator.runtimeAnimatorController != null
                && animator.runtimeAnimatorController.animationClips.Any(c => c != null && c.name == "AirlockOpening");
        }

        /// <summary>Client: the door the server faced it at, straight ahead of the placed body.</summary>
        private static AirLockOpener DoorAhead(Transform body, float within)
        {
            Vector3 forward = Flat(body.forward).normalized;
            return DoorsNear(body.position, within).FirstOrDefault(d =>
            {
                Vector3 offset = Flat(d.transform.position - body.position);
                float along = Vector3.Dot(offset, forward);
                return along > 1f && (offset - forward * along).magnitude < 0.5f;
            });
        }

        /// <summary>The airlocks whose colliders lie within <paramref name="radius"/> of <paramref name="from"/>, nearest first.</summary>
        private static IEnumerable<AirLockOpener> DoorsNear(Vector3 from, float radius) =>
            Physics.OverlapSphere(from, radius, Physics.AllLayers, QueryTriggerInteraction.Collide)
                .Select(c => c.GetComponentInParent<AirLockOpener>())
                .Where(d => d != null)
                .Distinct()
                .Where(d => Flat(d.transform.position - from).magnitude <= radius)
                .OrderBy(d => Flat(d.transform.position - from).sqrMagnitude)
                .ToList();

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

        /// <summary>
        /// Client: how far an airlock's two leaves have slid apart from shut, read off their colliders (LeftDoor, RightDoor) as
        /// this peer animates them.
        /// </summary>
        private sealed class LeafGauge
        {
            private readonly Transform _door;
            private readonly Collider _left;
            private readonly Collider _right;
            private readonly float _shutSpan;

            public LeafGauge(AirLockOpener door)
            {
                _door = door.transform;
                Collider[] solids = door.GetComponentsInChildren<Collider>(true).Where(c => !c.isTrigger).ToArray();
                _left = solids.FirstOrDefault(c => c.name == "LeftDoor");
                _right = solids.FirstOrDefault(c => c.name == "RightDoor");
                if (_left == null || _right == null)
                {
                    throw new InvalidOperationException($"airlock-approach: {door.name} has no LeftDoor/RightDoor colliders");
                }

                _shutSpan = Span();
                HalfDepth = Mathf.Abs(Vector3.Dot(_left.bounds.extents, Flat(_door.forward).normalized));
            }

            /// <summary>How far each leaf's collider reaches out from the door's plane (metres).</summary>
            public float HalfDepth { get; }

            /// <summary>How far the leaves have slid apart in all (metres; 0 shut).</summary>
            public float Opening() => Span() - _shutSpan;

            private float Span() => Mathf.Abs(Vector3.Dot(_right.bounds.center - _left.bounds.center, _door.right));
        }
    }
}
