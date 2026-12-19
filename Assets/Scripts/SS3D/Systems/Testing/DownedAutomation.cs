using FishNet;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using System;
using System.Collections;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for a Downed remote player (mppm:drag): the server shoots it Downed; its client checks its own
    /// body crawls and keeps its controller and hands.
    /// </summary>
    public static class DownedAutomation
    {
        private static readonly BodyZone[] CenterMass = { BodyZone.Chest, BodyZone.Groin };

        /// <summary>Server: M4 rounds into the first remote body, two at a time, until it is Downed.</summary>
        public static bool Handles(string opcode) => opcode is "down_client" or "assert_downed";

        /// <summary>
        /// Server: <c>down_client</c> shoots the first remote body Downed. Client: <c>assert_downed</c> checks the owned
        /// body crawls Downed here.
        /// </summary>
        public static IEnumerator Run(string opcode, float timeoutSeconds)
        {
            switch (opcode)
            {
                case "down_client":
                    yield return DownRemoteBody(timeoutSeconds);
                    TestSignal.Emit(nameof(DownedAutomation), "ClientDowned");
                    break;
                case "assert_downed":
                    yield return AssertOwnBodyDowned(timeoutSeconds);
                    TestSignal.Emit(nameof(DownedAutomation), "DownedSeen");
                    break;
                default:
                    throw new InvalidOperationException($"DownedAutomation has no step {opcode}");
            }
        }

        public static IEnumerator DownRemoteBody(float timeoutSeconds) => DownBody(RemoteHealth("down_client"), "down_client", timeoutSeconds);

        /// <summary>Server: M4 rounds into <paramref name="health"/>'s body, two at a time, until it is Downed.</summary>
        public static IEnumerator DownBody(HumanHealthController health, string step, float timeoutSeconds)
        {
            float start = Time.time;
            int rounds = 0;
            while (health.Snapshot.State != HealthState.Downed)
            {
                if (health.Snapshot.State != HealthState.Healthy || Time.time - start > timeoutSeconds)
                {
                    throw new InvalidOperationException(
                        $"{step}: {health.Snapshot.State} with shock {health.Snapshot.Shock:F0} after {rounds} rounds");
                }

                if (health.Snapshot.IncomingPain <= 0f)
                {
                    for (int i = 0; i < 2; i++, rounds++)
                    {
                        RangedHitEffects.ServerApplyLivingHit(RangedWeaponProfile.M4, health, CenterMass[rounds % 2]);
                    }
                }

                yield return null;
            }
        }

        /// <summary>Client: the owned body is Downed as this process sees it — crawling under the animator, not ragdolled.</summary>
        public static IEnumerator AssertOwnBodyDowned(float timeoutSeconds)
        {
            Entity entity = OwnBody();
            Ragdoll ragdoll = entity.GetComponent<Ragdoll>();
            HumanoidBodyStateMachine body = entity.GetComponent<HumanoidBodyStateMachine>();
            HumanHealthController health = entity.GetComponent<HumanHealthController>();
            yield return Wait(() => ragdoll.IsDowned && !ragdoll.IsFallingDowned && body.Snapshot.State == BodyState.Crawling && body.Snapshot.IsCrawling,
                timeoutSeconds, "assert_downed crawl");

            if (ragdoll.IsKnockedDown) throw new InvalidOperationException("assert_downed: a Downed body is ragdolled");
            if (health.Snapshot.State != HealthState.Downed) throw new InvalidOperationException($"assert_downed: health reads {health.Snapshot.State}");
            if (!entity.GetComponent<CharacterController>().enabled) throw new InvalidOperationException("assert_downed: the owner can't crawl (controller off)");
            if (!body.Capabilities.CanMove || !body.Capabilities.CanUseHands) throw new InvalidOperationException("assert_downed: crawling lost movement or hands");
            if (!entity.GetComponent<SS3D.Systems.Inventory.Containers.Hands>().SelectedHand.CanUseHand)
                throw new InvalidOperationException("assert_downed: the hand is unusable while Downed");
        }

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
                throw new InvalidOperationException("No owned body");
            return entity;
        }

        private static HumanHealthController RemoteHealth(string step)
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner && body.TryGetComponent(out HumanHealthController health))
                    return health;
            }

            throw new InvalidOperationException($"{step}: no remote body");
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
