using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Shuttles;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:shuttle-grid (Documents/plans/shuttle-grids.plan.md, Phase 1): a client rides a platform that
    /// flies round a circle beside the station, and both sides measure how still everything aboard keeps against its deck.
    /// <list type="bullet">
    /// <item><c>shuttle_platform</c>, the host: spawns the platform at rest, with items and the host's own body aboard.</item>
    /// <item><c>check_shuttle phase label</c>, the host: sets the phase up, tells the client to start, and checks what it wrote.</item>
    /// <item><c>ride_shuttle phase label</c>, the client: waits for the host's word, then stands or walks, and writes what it saw.</item>
    /// </list>
    /// Phases: <c>parked</c> (a walk on the platform at rest, what the others are held against), <c>stand</c>, <c>walk</c>,
    /// <c>stepoff</c> (a run off the front at rest, the baseline for <c>leave</c>), <c>settle</c> (a minute of flight with items and a ragdoll aboard), <c>leave</c> (a run off the front in flight) and
    /// <c>board</c> (the platform scoops up a body floating at rest). <c>haul</c> slides a locker from the station's floor onto
    /// the shuttle's (<see cref="ShuttleGridHaul"/>), and in <c>bystand</c> the client stands on a floor of the station's in the
    /// middle of the circle and must see the platform where the server had it at that tick (<see cref="ShuttleGridBystander"/>).
    /// </summary>
    public sealed class ShuttleGridAutomation : IRemoteProofSteps
    {
        private const float StandSeconds = 8f;
        private const float SettleSeconds = 60f;

        /// <summary>
        /// A limp body lies still well within this (2.8 to 6 s over 30 knockdowns in flight). Its drift is measured from then on.
        /// </summary>
        private const float MaxRestSeconds = 15f;

        /// <summary>The rider's spot, in the platform's coordinates: a walk ahead (+Z) has 10 m of deck.</summary>
        private static readonly Vector3 RiderSpot = new(0f, 0f, -4f);
        private static readonly Vector3 HostSpot = new(-4f, 0f, 3f);
        private static readonly Vector3 LeaveSpot = new(0f, 0f, 3f);

        /// <summary>The targets (metres).</summary>
        private const float MaxStandDrift = 0.02f;
        private const float MaxCorrection = 0.05f;
        private const float TickOfWalking = 0.14f;
        private const float MaxCargoDrift = 0.05f;

        /// <summary>
        /// A tick of the grid's way: a late input costs that. Changing grids itself shows nothing (BodyRootSmoother), where
        /// taking the server's word for it unsmoothed would be metres.
        /// </summary>
        private const float MaxCrossingSnap = ShuttleGridCircle.FullSpeed / 30f;

        /// <summary>1 cm at 60 frames a second and full speed; as a share of the step, so a slower editor is held to the same.</summary>
        private const float MaxStepShare = 0.06f;

        /// <summary>
        /// A server frame longer than the client goes on without poses is a hitch: the platform goes straight on, then the
        /// client's clock hurries for a second or so. One while the phase was set up counts too.
        /// </summary>
        private const float ServerHitchSeconds = GridTrack.MaxAheadTicks / 30f;
        private const float MaxBytesPerSecond = 1024f;

        private static readonly string[] CargoIds = { Items.Wrench, Items.Crowbar, Items.ToolboxBlue, Items.Beaker, Items.FireExtinguisher };

        private static ShuttleGrid Platform => SceneRegistry<ShuttleGrid>.All.FirstOrDefault();

        public bool Handles(string opcode) => opcode is "shuttle_platform" or "check_shuttle" or "ride_shuttle";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "shuttle_platform" => SpawnPlatform(timeoutSeconds),
            "check_shuttle" => Check(args[0], args[1], timeoutSeconds),
            _ => ShuttleGridRide.Ride(args[0], args[1], timeoutSeconds),
        };

        internal static string GoFile(string phase, string label) => PathOf($"{phase}-{label}-go");

        internal static string RideFile(string phase, string label) => PathOf($"{phase}-{label}-ride");

        internal static float SecondsOf(string phase) => phase == "settle" ? SettleSeconds : StandSeconds;

        /// <summary>Written aside and moved, so the other side never reads half a file.</summary>
        internal static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path + ".part", text);
            File.Move(path + ".part", path);
        }

        internal static void WriteTrace(string phase, string label, string side, ShuttleGridWatch watch)
        {
            if (phase is "leave" or "board" or "stepoff")
            {
                Write(PathOf($"{phase}-{label}-trace-{side}"), watch.Trace);
            }
        }

        internal static IEnumerator Wait(Func<bool> done, float timeoutSeconds, string what)
        {
            float start = Time.time;
            while (!done())
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"shuttle-grid: timed out waiting for {what}");
                }

                yield return null;
            }
        }

        internal static string PathOf(string name) =>
            Path.Combine(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, $"shuttle-grid-{name}.txt");

        /// <summary>Two editors draw 14 frames a second here, and that is then what gets measured: neither side draws the scene.</summary>
        internal static void DrawNothing()
        {
            foreach (Camera camera in Camera.allCameras)
            {
                camera.cullingMask = 0;
            }
        }

        private static IEnumerator SpawnPlatform(float timeoutSeconds)
        {
            Entity host = null;
            yield return Wait(() => SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out host), timeoutSeconds, "the host's body");
            DrawNothing();
            Vector3 centre = ClearCentre(host.transform.position);
            NetworkObject prefab = null;
            for (int i = 0; i < InstanceFinder.NetworkManager.SpawnablePrefabs.GetObjectCount(); i++)
            {
                NetworkObject candidate = InstanceFinder.NetworkManager.SpawnablePrefabs.GetObject(true, i);
                if (candidate != null && candidate.GetComponent<ShuttleGrid>() != null)
                {
                    prefab = candidate;
                }
            }

            NetworkObject platform = Object.Instantiate(prefab, ShuttleGridCircle.StartFor(centre), Quaternion.identity);
            InstanceFinder.ServerManager.Spawn(platform);
            ShuttleGrid grid = platform.GetComponent<ShuttleGrid>();
            platform.gameObject.AddComponent<ShuttleGridCircle>().Fly(grid, centre);
            Physics.SyncTransforms();

            List<Item> items = new();
            for (int i = 0; i < CargoIds.Length; i++)
            {
                Vector3 local = new(4.5f, 0.3f, -5f + (1.5f * i));
                items.Add(SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(CargoIds[i], grid.Shown.PointToWorld(local), 30f * i));
            }

            EntityInvincibility.SetServer(host.Owner.ClientId, true);
            Put(host, grid, HostSpot);
            yield return new WaitForSeconds(3f);
            TestSignal.Emit(null, "ShuttlePlatform", FormattableString.Invariant($"at {platform.transform.position}, circling {centre}; ")
                + string.Join(", ", items.Select(item => FormattableString.Invariant(
                    $"{item.name} at {grid.Shown.PointToLocal(item.transform.position):F2} in {(item.transform.parent != null ? item.transform.parent.name : "nothing")} kinematic={item.GetComponent<Rigidbody>().isKinematic}"))));
        }

        /// <summary>A circle's centre with open space all round it, the platform's own length and more past its edge.</summary>
        private static Vector3 ClearCentre(Vector3 from)
        {
            float clear = ShuttleGridCircle.Radius + 20f;
            for (float away = 60f; away < 500f; away += 20f)
            {
                Vector3 centre = new(from.x + away, 0f, from.z);
                bool open = true;
                for (float x = -clear; x <= clear && open; x += 2f)
                {
                    for (float z = -clear; z <= clear && open; z += 2f)
                    {
                        open = HumanoidSpaceSupport.GetDeckAt(centre + new Vector3(x, 0f, z)) != HumanoidSupportState.Supported;
                    }
                }

                if (open)
                {
                    return centre;
                }
            }

            throw new InvalidOperationException("shuttle-grid: no open space beside the station");
        }

        private static void Put(Entity body, ShuttleGrid grid, Vector3 local) =>
            BodyMover.ServerTeleport(body.gameObject, grid.Shown.PointToWorld(local), grid.Shown.Rotation);

        private static IEnumerator Check(string phase, string label, float timeoutSeconds)
        {
            Entity rider = null;
            yield return Wait(() => (rider = SubSystems.Get<EntitySubSystem>().SpawnedPlayers.FirstOrDefault(
                body => body != null && !body.IsOwner && body.Owner.IsActive)) != null, timeoutSeconds, "the client's body");
            ShuttleGrid grid = Platform;
            ShuttleGridCircle circle = grid.GetComponent<ShuttleGridCircle>();
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity host);
            circle.TargetSpeed = phase is "parked" or "stepoff" or "haul" ? 0f : ShuttleGridCircle.FullSpeed;
            yield return Wait(() => Mathf.Approximately(circle.Speed, circle.TargetSpeed), timeoutSeconds, "the platform's speed");

            if (phase == "haul")
            {
                // Aboard, or the client is too far off to be sent the locker.
                Put(rider, grid, RiderSpot);
                yield return ShuttleGridHaul.Run(grid, label, timeoutSeconds);
                yield break;
            }

            float rested = 0f;
            bool leaves = phase is "leave" or "board" or "stepoff";
            EntityInvincibility.SetServer(rider.Owner.ClientId, !leaves);
            if (leaves)
            {
                AttachedContainer suit = rider.GetComponent<HumanInventory>().Containers.First(slot => slot.ContainerType == ContainerType.ExoSuit);
                if (suit.Empty)
                {
                    SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.SyndicateHardsuit, suit);
                }
            }

            if (phase == "settle")
            {
                EntityInvincibility.SetServer(host.Owner.ClientId, false);
                Ragdoll ragdoll = host.GetComponent<Ragdoll>();
                ragdoll.ServerKnockdown(SettleSeconds * 3f);
                float from = Time.time;
                yield return new WaitUntil(() => ragdoll.IsResting || Time.time - from > MaxRestSeconds);
                rested = Time.time - from;
            }

            if (phase == "board")
            {
                // In the platform's way, floating at rest: the client has the teleport well before it comes.
                BodyMover.ServerTeleport(rider.gameObject, circle.Ahead(4f), Quaternion.identity);
            }
            else if (phase == "bystand")
            {
                ShuttleGridBystander.LayFloor(circle.Centre);
                BodyMover.ServerTeleport(rider.gameObject, circle.Centre, Quaternion.identity);
            }
            else
            {
                Put(rider, grid, phase is "leave" or "stepoff" ? LeaveSpot : RiderSpot);
            }

            float setupFrame = 0f;
            for (float settled = Time.time + 1.5f; Time.time < settled;)
            {
                yield return null;
                setupFrame = Mathf.Max(setupFrame, Time.deltaTime);
            }

            ShuttleGridWatch watch = new(grid, rider, host);
            long bytes = grid.ServerBytesPerClient;
            float start = Time.time;
            Write(GoFile(phase, label), FormattableString.Invariant($"{circle.Speed}"));
            string file = RideFile(phase, label);
            while (!File.Exists(file))
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"shuttle-grid: the client never finished {phase} {label}");
                }

                yield return new WaitForEndOfFrame();
                watch.Frame();
            }

            float bytesPerSecond = (grid.ServerBytesPerClient - bytes) / (Time.time - start);
            WriteTrace(phase, label, "server", watch);
            string[] seen = File.ReadAllLines(file);
            Dictionary<string, float> values = Values(file);
            List<Rigidbody> cargo = grid.GetComponentsInChildren<Item>().Select(item => item.GetComponent<Rigidbody>()).ToList();
            string report = $"{phase} {label}: client {seen[0]} | server {watch.Report()} " + FormattableString.Invariant(
                $"bytes/s={bytesPerSecond:F0} aboard={cargo.Count} asleep={cargo.Count(body => body.IsSleeping())} speed={circle.Speed:F1} setupFrame={setupFrame:F3} rested={rested:F1} strayed={watch.Strayed}")
                + (seen.Length > 1 ? $" | {seen[1]}" : string.Empty);
            TestSignal.Emit(null, "ShuttleGridMeasured", report);
            bool hitch = Mathf.Max(setupFrame, watch.LongestFrame) > ServerHitchSeconds;
            List<string> failed = Judge(phase, label, values, watch, hitch, bytesPerSecond, cargo.Count);
            if (rested >= MaxRestSeconds)
            {
                failed.Add("the ragdoll never came to rest");
            }

            if (phase == "bystand")
            {
                ShuttleGridBystander.Judge(circle, label, hitch, failed);
                ShuttleGridBystander.LiftFloor(circle.Centre);
            }

            Miss(phase, label, failed);

            if (phase == "board" && Directory.GetFiles(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, "shuttle-grid-*-failed.txt") is { Length: > 0 } missed)
            {
                throw new InvalidOperationException("shuttle-grid: " + string.Join(" | ", missed.Select(path => $"{Path.GetFileNameWithoutExtension(path)}: {File.ReadAllText(path)}")));
            }
        }

        /// <summary>Every phase is measured before the run fails: the numbers are the point.</summary>
        internal static void Miss(string phase, string label, List<string> failed)
        {
            if (failed.Count == 0)
            {
                return;
            }

            Write(PathOf($"{phase}-{label}-failed"), string.Join("; ", failed));
            TestSignal.Emit(null, "ShuttleGridMissed", $"{phase} {label}: {string.Join("; ", failed)}");
        }

        internal static Dictionary<string, float> Values(string file) => File.ReadLines(file).First().Split(' ').Select(pair => pair.Split('='))
            .ToDictionary(pair => pair[0], pair => float.Parse(pair[1], CultureInfo.InvariantCulture));

        private static List<string> Judge(string phase, string label, Dictionary<string, float> client, ShuttleGridWatch server, bool hitch, float bytesPerSecond, int aboard)
        {
            List<string> failed = new();
            void Expect(bool good, string what)
            {
                if (!good)
                {
                    failed.Add(what);
                }
            }

            Expect(bytesPerSecond < MaxBytesPerSecond, "the platform costs more than 1 KB/s");
            float allowedShare = hitch ? GridClock.MaxLean + MaxStepShare : MaxStepShare;
            Expect(client["gridStepShare"] < allowedShare, "the client saw the platform step");
            if (phase == "bystand")
            {
                Expect(client["otherDrift"] < MaxStandDrift, "seen from the station, a standing rider drifted");
            }

            if (phase == "stand")
            {
                Expect(client["drift"] < MaxStandDrift, "the standing rider drifted on its own screen");
                Expect(server.RiderDrift < MaxStandDrift, "the server's copy of the standing rider drifted");
                Expect(client["otherDrift"] < MaxStandDrift, "another standing rider drifted on the client's screen");
            }

            if (phase is "stand" or "walk")
            {
                // The walk at rest is the baseline: a flight may cost no more than that. One late input costs a tick of walking,
                // at rest as in flight, and a few seconds' walk may or may not have one.
                float allowed = Mathf.Max(phase == "walk" ? TickOfWalking : MaxCorrection, Values(RideFile("parked", label))["worst"]);
                Expect(client["worst"] <= allowed, "the rider was corrected more than on the platform at rest");
            }

            if (phase == "settle")
            {
                Expect(aboard == CargoIds.Length, "not every item is aboard");
                Expect(client["cargo"] >= CargoIds.Length + 2, "the client has not everything aboard");
                Expect(client["cargoDrift"] < MaxCargoDrift && server.CargoDrift < MaxCargoDrift, "an item or a locker drifted");
                Expect(client["otherDrift"] < MaxCargoDrift && server.HostDrift < MaxCargoDrift, "the ragdoll drifted");
            }

            if (phase is "leave" or "board")
            {
                Expect(client["changes"] >= 1f, "the rider never changed grids");
                float allowed = Mathf.Max(MaxCrossingSnap, Values(RideFile("stepoff", label))["crossingSnap"]);
                Expect(client["crossingSnap"] <= allowed, "the rider's own screen snapped");
            }

            return failed;
        }
    }
}
