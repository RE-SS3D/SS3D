using System;
using System.Collections;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Abilities;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Observing;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:ghost-jump (plan <c>ghost-jump-ability-bar</c> todo <c>mppm</c>): the server kills a
    /// remote player; its client, now a ghost, asks for the list three times, jumps to the host's living body and checks
    /// it stays there for 2 s; the server checks the same on its copy; the host's (living) client never got a list.
    /// </summary>
    public sealed class GhostJumpAutomation : IRemoteProofSteps
    {
        private const float HoldSeconds = 2f;
        private const float LandedMetres = 1.5f;

        public bool Handles(string opcode) => opcode is "ghostjump_kill_client" or "ghostjump_to_host"
            or "assert_client_ghost_near_host" or "assert_no_roster";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            switch (opcode)
            {
                case "ghostjump_kill_client":
                    RemoteBody("ghostjump_kill_client", ghost: false).Kill();
                    TestSignal.Emit(nameof(GhostJumpAutomation), "ClientKilled");
                    break;
                case "ghostjump_to_host":
                    yield return JumpToHost(timeoutSeconds);
                    break;
                case "assert_client_ghost_near_host":
                    yield return AssertServerHolds(timeoutSeconds);
                    break;
                case "assert_no_roster":
                    if (GhostRosterClient.ReceivedCount != 0)
                        throw new InvalidOperationException($"assert_no_roster: a living client received {GhostRosterClient.ReceivedCount} ghost lists");
                    TestSignal.Emit(nameof(GhostJumpAutomation), "NoRosterOnLivingClient");
                    break;
                default:
                    throw new InvalidOperationException($"GhostJumpAutomation has no step {opcode}");
            }
        }

        /// <summary>Client: as a ghost, asks for the list three times, jumps to the one living body and holds there.</summary>
        private static IEnumerator JumpToHost(float timeoutSeconds)
        {
            Entity ghost = null;
            yield return Wait(() => (ghost = OwnEntity()) != null && ghost.TryGetComponent(out HumanoidGhostController _),
                timeoutSeconds, "ghostjump_to_host: this client becomes a ghost");
            AbilitySubSystem abilities = SubSystems.Get<AbilitySubSystem>();
            yield return Wait(() => abilities.Slots.Sources.OfType<GhostJumpAbility>().Any(), timeoutSeconds, "the jump on the bar");
            GhostJumpAbility jump = abilities.Slots.Sources.OfType<GhostJumpAbility>().First();

            for (int i = 1; i <= 3; i++)
            {
                int before = GhostRosterClient.ReceivedCount;
                jump.RequestRoster();
                yield return Wait(() => GhostRosterClient.ReceivedCount > before, timeoutSeconds, $"list {i}");
                yield return new WaitForSeconds(0.2f);
            }

            GhostRosterEntry target = jump.Roster.FirstOrDefault(e => e.Group == GhostRosterGroup.Alive);
            if (target.ObjectId == 0 && jump.Roster.All(e => e.Group != GhostRosterGroup.Alive))
                throw new InvalidOperationException($"ghostjump_to_host: no living player on the list ({jump.Roster.Count} rows)");
            Transform body = FindEntity(target.ObjectId)?.transform;
            if (body == null)
                throw new InvalidOperationException("ghostjump_to_host: this client doesn't see the target's body");

            yield return new WaitForSeconds(1.1f); // the rate limit's window
            Vector3 from = ghost.transform.position;
            jump.JumpTo(target.ObjectId);
            yield return Wait(() => jump.LastResultLine.StartsWith("Jumped to", StringComparison.Ordinal), timeoutSeconds,
                "ghostjump_to_host: the result line");

            float worstFrame = 0f;
            float start = Time.time;
            while (Time.time - start < HoldSeconds)
            {
                worstFrame = Mathf.Max(worstFrame, Time.unscaledDeltaTime);
                float off = Planar(ghost.transform.position, body.position);
                if (off > LandedMetres)
                    throw new InvalidOperationException($"ghostjump_to_host: the ghost is {off:F2} m from its target {Time.time - start:F2} s after the jump");
                yield return null;
            }

            TestSignal.Emit(ghost, "GhostJumpHeld",
                $"{Planar(from, body.position):F1} m jump, {jump.Roster.Count} rows, {GhostRosterClient.ReceivedCount} lists, worst frame {worstFrame * 1000f:F1} ms");
        }

        /// <summary>Server: the remote ghost reaches the host's body and stays within 1.5 m for 2 s.</summary>
        private static IEnumerator AssertServerHolds(float timeoutSeconds)
        {
            Entity ghost = null;
            yield return Wait(() => (ghost = RemoteBody(null, ghost: true)) != null, timeoutSeconds, "a remote ghost");
            Entity host = OwnEntity();
            if (host == null)
                throw new InvalidOperationException("assert_client_ghost_near_host: the host has no body");

            yield return Wait(() => Planar(ghost.transform.position, host.transform.position) <= LandedMetres, timeoutSeconds,
                "assert_client_ghost_near_host: the remote ghost arrives");
            float start = Time.time;
            while (Time.time - start < HoldSeconds)
            {
                float off = Planar(ghost.transform.position, host.transform.position);
                if (off > LandedMetres)
                    throw new InvalidOperationException($"assert_client_ghost_near_host: the server's copy moved {off:F2} m away (snapped back?)");
                yield return null;
            }

            TestSignal.Emit(nameof(GhostJumpAutomation), "ServerSawGhostHold");
        }

        private static float Planar(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static Entity OwnEntity() =>
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity) ? entity : null;

        private static Entity FindEntity(int objectId)
        {
            foreach (Entity entity in SceneRegistry<Entity>.All)
            {
                if (entity != null && entity.ObjectId == objectId)
                    return entity;
            }

            return null;
        }

        /// <summary>Server: the first spawned player someone else owns, a body or a ghost.</summary>
        private static Entity RemoteBody(string step, bool ghost)
        {
            foreach (Entity entity in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (entity != null && !entity.IsOwner && entity.TryGetComponent(out HumanoidGhostController _) == ghost)
                    return entity;
            }

            if (step == null)
                return null;
            throw new InvalidOperationException($"{step}: no remote {(ghost ? "ghost" : "body")}");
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
