using System;
using System.Collections;
using System.Linq;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:seat (Documents/plans/sitting.plan.md): the host sits in an office chair, rolls across the
    /// floor in it, is shoved out of it and gets up, and a remote client checks each on its own copies of the body and the
    /// chair (the seat's SyncVars, the body's snapshot, the chair's network transform). Then the host sits again while the
    /// client is away, and the client, rejoined, must find the body in the chair from the spawn copies alone. The server's
    /// moments go to the temp folder through <see cref="FurnitureDragAutomation"/>'s marks.
    /// </summary>
    public sealed class SeatAutomation : IRemoteProofSteps
    {
        private const string Chair = "OfficeChair";

        /// <summary>The marks' name, apart from mppm:drag-furniture's office chair.</summary>
        private const string MarkName = "OfficeChair-seat";

        /// <summary>How hard the host's chair is pushed to roll, metres a second, and how fast it spins as it goes (degrees a second).</summary>
        private const float RollSpeed = 2.5f;
        private const float RollSpin = 200f;

        /// <summary>How long the host waits after a client first observes the chair, and between moments, so it sees each settle.</summary>
        private const float ObserveSeconds = 3f;

        /// <summary>How long a client gives its copies to show a moment the server has marked (seconds).</summary>
        private const float ShowSeconds = 4f;

        /// <summary>The body sits this close to its chair's sit point on a client (metres, along the floor).</summary>
        private const float SitTolerance = 0.35f;

        /// <summary>The client's chair must come to rest this close to the server's (metres).</summary>
        private const float RestTolerance = 0.15f;

        /// <summary>The roll must carry the chair at least this far for the check to mean anything (metres).</summary>
        private const float MinRoll = 0.5f;

        public bool Handles(string opcode) => opcode is "seat_for_watcher" or "assert_seat_watched" or "assert_seat_late_join";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "seat_for_watcher" => SeatForWatcher(timeoutSeconds),
            "assert_seat_watched" => AssertWatched(timeoutSeconds),
            "assert_seat_late_join" => AssertLateJoin(timeoutSeconds),
            _ => throw new InvalidOperationException($"SeatAutomation has no step {opcode}"),
        };

        /// <summary>
        /// Server: places an office chair by the host's body, and once a client sees it, sits, rolls, is shoved out and gets up,
        /// marking each; then waits for the client to leave, sits again, and waits for it to come back.
        /// </summary>
        private static IEnumerator SeatForWatcher(float timeoutSeconds)
        {
            yield return FurnitureDragAutomation.Place(Chair);
            PlacedTileObject placed = FurnitureDragAutomation.Dragged;
            Vector3 along = FurnitureDragAutomation.PullDirection;
            SeatAnchor seat = placed.GetComponent<SeatAnchor>();
            Require(seat != null, $"seat_for_watcher: {Chair} has no SeatAnchor");
            yield return Wait(() => placed.NetworkObject.Observers.Any(c => !c.IsLocalClient), timeoutSeconds,
                "seat_for_watcher: a remote client to observe the chair");
            yield return new WaitForSeconds(ObserveSeconds);

            Entity host = FurnitureDragAutomation.HostBody();
            HumanoidBodyStateMachine body = host.GetComponent<HumanoidBodyStateMachine>();
            Ragdoll ragdoll = host.GetComponent<Ragdoll>();
            yield return Sit(body, seat, timeoutSeconds);
            FurnitureDragAutomation.Mark(MarkName, "seated", placed);
            yield return new WaitForSeconds(ObserveSeconds);

            // The sitter is pushed, as a spray or a bump pushes it: the chair rolls with the body in it.
            Vector3 before = placed.transform.position;
            host.GetComponent<HumanoidLivingController>().ServerAddSeatPush(along * RollSpeed, SeatRules.MaxGlide, RollSpin);
            yield return Wait(() => FurnitureDragAutomation.Planar(placed.transform.position - before) > MinRoll, timeoutSeconds,
                "seat_for_watcher: the pushed chair to roll");
            yield return new WaitForSeconds(ObserveSeconds);
            Require(body.Snapshot.State == BodyState.Seated, "seat_for_watcher: the roll threw the host out of the chair");
            FurnitureDragAutomation.Mark(MarkName, "rolled", placed);
            yield return new WaitForSeconds(ObserveSeconds);

            GameObject shover = new("SeatAutomation shover");
            try
            {
                shover.transform.position = host.transform.position - along;
                Require(BodyShove.ServerKnockOutOfSeat(host.gameObject, shover.transform), "seat_for_watcher: the shove didn't take");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shover);
            }

            yield return Wait(() => seat.Phase == SeatPhase.Empty && body.Snapshot.State != BodyState.Seated, timeoutSeconds,
                "seat_for_watcher: the shove to empty the chair");
            FurnitureDragAutomation.Mark(MarkName, "shoved", placed);
            yield return Wait(() => !ragdoll.IsKnockedDown && body.Snapshot.State == BodyState.Locomotion, timeoutSeconds,
                "seat_for_watcher: the host to get up");
            FurnitureDragAutomation.Mark(MarkName, "stood", placed);

            yield return Wait(() => RemoteClients() == 0, timeoutSeconds, "seat_for_watcher: the client to leave");
            yield return Sit(body, seat, timeoutSeconds);
            Require(RemoteClients() == 0, "seat_for_watcher: the client came back before the host sat; lengthen its wait before reconnect");
            FurnitureDragAutomation.Mark(MarkName, "resat", placed);
            TestSignal.Emit(placed, "SeatSetForLateJoin", $"{placed.transform.position}");
            yield return Wait(() => RemoteClients() > 0, timeoutSeconds, "seat_for_watcher: the client to come back");
        }

        /// <summary>Server: the host's body steps up to the chair and sits down in it.</summary>
        private static IEnumerator Sit(HumanoidBodyStateMachine body, SeatAnchor seat, float timeoutSeconds)
        {
            Vector3 spot = seat.SitTransform.position + (seat.Facing * Vector3.forward * 0.8f);
            spot.y = body.transform.position.y;
            BodyMover.ServerTeleport(body.gameObject, spot, seat.Facing);
            yield return new WaitForSeconds(0.5f);
            body.ServerTrySit(seat);
            yield return Wait(() => seat.Phase == SeatPhase.Seated && body.Snapshot.State == BodyState.Seated, timeoutSeconds,
                $"seat_for_watcher: the host to sit (seat {seat.Phase}, body {body.Snapshot.State})");
        }

        /// <summary>
        /// Client: its copies of the host's body and chair show each moment the server marks: seated in it, rolled along with
        /// it to where the server's chair stopped, out of it with the chair empty, and up again.
        /// </summary>
        private static IEnumerator AssertWatched(float timeoutSeconds)
        {
            FurnitureDragAutomation.PlacedRecord seated = default;
            yield return Wait(() => FurnitureDragAutomation.TryReadMark(MarkName, "seated", out seated), timeoutSeconds,
                "assert_seat_watched: the host to sit");
            SeatAnchor seat = null;
            HumanoidBodyStateMachine body = null;
            yield return Wait(() => (seat = ChairCopy(seated.ObjectId)) != null && (body = HostBody()) != null, ShowSeconds,
                "assert_seat_watched: the host's chair and body");
            yield return Show(() => SitsIn(body, seat), () => $"seated: {Describe(body, seat)}");

            Vector3 last = seat.transform.position;
            int moves = 0;
            FurnitureDragAutomation.PlacedRecord rolled = default;
            yield return Wait(() =>
            {
                Vector3 now = seat.transform.position;
                moves += FurnitureDragAutomation.Planar(now - last) > 0.005f ? 1 : 0;
                last = now;
                return FurnitureDragAutomation.TryReadMark(MarkName, "rolled", out rolled);
            }, timeoutSeconds, "assert_seat_watched: the host to roll");
            yield return new WaitForSeconds(1f);
            float rolledFar = FurnitureDragAutomation.Planar(rolled.Position - seated.Position);
            float gap = FurnitureDragAutomation.Planar(seat.transform.position - rolled.Position);
            string roll = $"the server rolled the chair {rolledFar:F2} m; this client saw it move over {moves} frames and rest {gap:F3} m away";
            Require(rolledFar >= MinRoll && moves >= 10 && gap <= RestTolerance, $"assert_seat_watched: {roll}");
            Require(SitsIn(body, seat), $"assert_seat_watched: the body didn't roll with the chair: {Describe(body, seat)}");

            yield return Wait(() => FurnitureDragAutomation.TryReadMark(MarkName, "shoved", out _), timeoutSeconds,
                "assert_seat_watched: the host to be shoved out");
            Ragdoll ragdoll = body.GetComponent<Ragdoll>();
            yield return Show(() => seat.Phase == SeatPhase.Empty && seat.Sitter == null && body.Snapshot.State != BodyState.Seated,
                () => $"shoved out: {Describe(body, seat)}");

            yield return Wait(() => FurnitureDragAutomation.TryReadMark(MarkName, "stood", out _), timeoutSeconds,
                "assert_seat_watched: the host to get up");
            yield return Show(() => !ragdoll.IsKnockedDown && body.Snapshot.State == BodyState.Locomotion && !SeatRegistry.TryGetSeatOf(body.gameObject, out _),
                () => $"up again: {Describe(body, seat)}, knocked down {ragdoll.IsKnockedDown}");

            string seen = $"sat, {roll}, was shoved out and got up";
            Debug.Log($"[SeatAutomation] {seen}");
            TestSignal.Emit(seat, "SeatWatched", seen);
        }

        /// <summary>Client, rejoined: the host's body sits in its chair, from the spawn copies alone.</summary>
        private static IEnumerator AssertLateJoin(float timeoutSeconds)
        {
            FurnitureDragAutomation.PlacedRecord resat = default;
            yield return Wait(() => FurnitureDragAutomation.TryReadMark(MarkName, "resat", out resat), timeoutSeconds,
                "assert_seat_late_join: the host to sit again");
            SeatAnchor seat = null;
            HumanoidBodyStateMachine body = null;
            yield return Wait(() => (seat = ChairCopy(resat.ObjectId)) != null && (body = HostBody()) != null, timeoutSeconds,
                "assert_seat_late_join: the host's chair and body");
            yield return Show(() => SitsIn(body, seat), () => $"late join: {Describe(body, seat)}");
            float gap = FurnitureDragAutomation.Planar(seat.transform.position - resat.Position);
            Require(gap <= RestTolerance, $"assert_seat_late_join: the chair stands {gap:F3} m from the server's");

            string seen = $"a late joiner sees the host seated: {Describe(body, seat)}";
            Debug.Log($"[SeatAutomation] {seen}");
            TestSignal.Emit(seat, "SeatLateJoinSeen", seen);
        }

        private static bool SitsIn(HumanoidBodyStateMachine body, SeatAnchor seat) =>
            body.Snapshot.State == BodyState.Seated && seat.Phase == SeatPhase.Seated && seat.Sitter == body.gameObject
            && SeatRegistry.TryGetSeatOf(body.gameObject, out ISeat registered) && ReferenceEquals(registered, seat)
            && FurnitureDragAutomation.Planar(body.transform.position - seat.SitTransform.position) <= SitTolerance;

        private static string Describe(HumanoidBodyStateMachine body, SeatAnchor seat) =>
            $"body {body.Snapshot.State} {FurnitureDragAutomation.Planar(body.transform.position - seat.SitTransform.position):F2} m from the sit point, "
            + $"seat {seat.Phase} holding {(seat.Sitter == null ? "nobody" : seat.Sitter == body.gameObject ? "the host" : seat.Sitter.name)}";

        private static SeatAnchor ChairCopy(int objectId) =>
            InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(objectId, out NetworkObject copy) && copy != null
                ? copy.GetComponent<SeatAnchor>()
                : null;

        /// <summary>The body a remote player owns: the host's, for this client.</summary>
        private static HumanoidBodyStateMachine HostBody() =>
            SubSystems.Get<EntitySubSystem>().SpawnedPlayers
                .Where(player => player != null)
                .Select(player => player.GetComponent<HumanoidBodyStateMachine>())
                .FirstOrDefault(b => b != null && b.Owner.IsValid && !b.IsOwner);

        private static int RemoteClients() =>
            InstanceFinder.ServerManager.Clients.Values.Count(connection => !connection.IsLocalClient);

        /// <summary>Waits up to <see cref="ShowSeconds"/> for <paramref name="shown"/>, failing with what this client shows instead.</summary>
        private static IEnumerator Show(Func<bool> shown, Func<string> seen)
        {
            float start = Time.time;
            while (!shown())
            {
                if (Time.time - start > ShowSeconds)
                    throw new TimeoutException($"After {ShowSeconds}s this client shows {seen()}");
                yield return null;
            }
        }

        private static void Require(bool condition, string otherwise)
        {
            if (!condition)
                throw new InvalidOperationException(otherwise);
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");
                yield return null;
            }
        }
    }
}
