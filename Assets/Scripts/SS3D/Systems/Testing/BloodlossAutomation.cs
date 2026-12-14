using System;
using System.Collections;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Steps for mppm:bloodloss (health GitBook parity plan, todo <c>rig-mppm</c>): the server sets a remote body's
    /// blood ratio as the <c>blood</c> command does (<c>blood_client 0.5</c>); the remote client checks its body reads
    /// faint (no sprint, speed capped) and a held sprint stays at walk; after <c>blood_client 1</c> the same toggle runs
    /// again, so the check isn't vacuous.
    /// </summary>
    public static class BloodlossAutomation
    {
        public static bool Handles(string opcode) => opcode is "blood_client" or "assert_faint" or "assert_sprints_again";

        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "blood_client" => SetRemoteBlood(float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture)),
            "assert_faint" => AssertFaint(timeoutSeconds),
            "assert_sprints_again" => AssertSprintsAgain(timeoutSeconds),
            _ => throw new InvalidOperationException($"BloodlossAutomation has no step {opcode}"),
        };

        /// <summary>Server: sets the first remote body's blood ratio, through the same call as the <c>blood</c> command.</summary>
        private static IEnumerator SetRemoteBlood(float ratio)
        {
            HumanHealthController health = RemoteHealth();
            if (!health.SetPool(SystemicPool.Blood, ratio))
            {
                throw new InvalidOperationException("blood_client: the remote body is invincible");
            }

            yield return null;
            Debug.Log($"[BloodlossAutomation] remote blood {ratio:F2}: CanSprint {health.Snapshot.CanSprint}, speed {health.Snapshot.MovementSpeedMultiplier:F2}");
        }

        private static HumanHealthController RemoteHealth()
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner && body.TryGetComponent(out HumanHealthController health))
                {
                    return health;
                }
            }

            throw new InvalidOperationException("blood_client: no remote body");
        }

        /// <summary>Client: the owned body's snapshot says faint, and toggling run leaves it walking.</summary>
        private static IEnumerator AssertFaint(float timeoutSeconds)
        {
            Entity entity = OwnBody();
            HumanHealthController health = entity.GetComponent<HumanHealthController>();
            HumanoidLivingController controller = entity.GetComponent<HumanoidLivingController>();
            yield return Wait(() => !health.Snapshot.CanSprint, timeoutSeconds, "assert_faint CanSprint false");

            if (health.Snapshot.MovementSpeedMultiplier > HealthConstants.BloodFaintSpeedCap + 0.001f)
            {
                throw new InvalidOperationException(
                    $"assert_faint: speed {health.Snapshot.MovementSpeedMultiplier:F2} above the faint cap {HealthConstants.BloodFaintSpeedCap:F2}");
            }

            controller.SetRunToggleForTesting(true);
            yield return null;
            if (controller.IsRunning)
            {
                throw new InvalidOperationException("assert_faint: a faint body sprints when run is held");
            }

            Debug.Log($"[BloodlossAutomation] faint: speed {health.Snapshot.MovementSpeedMultiplier:F2}, run held, still walking");
        }

        /// <summary>Client: with blood restored, the run toggle still held from <c>assert_faint</c> sprints again.</summary>
        private static IEnumerator AssertSprintsAgain(float timeoutSeconds)
        {
            Entity entity = OwnBody();
            HumanoidLivingController controller = entity.GetComponent<HumanoidLivingController>();
            controller.SetRunToggleForTesting(true);
            yield return Wait(() => controller.IsRunning, timeoutSeconds, "assert_sprints_again");
            controller.SetRunToggleForTesting(false);
        }

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
            {
                throw new InvalidOperationException("No owned body");
            }

            return entity;
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");
                }

                yield return null;
            }
        }
    }
}
