using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:late-join-poses (Documents/architecture/systems/body-network.md Phase 2, S5): a body
    /// held in a pose comes back in that pose for a client that joins after it, with no <c>NetworkAnimator</c> to seed its
    /// Animator. The host poses its own body while the client is away (kneeling, Downed lying); the client rejoins and waits for
    /// the host's body to show the pose. The spawn copy of the body's timeline events is all it gets.
    /// </summary>
    public static class LateJoinPoseAutomation
    {
        /// <summary>How long a rejoined client gives the host's body to settle into its pose (seconds).</summary>
        private const float SettleSeconds = 6f;

        /// <summary>How long the host holds the Downed pose once the client is back: it still has to load the station, then settle (seconds).</summary>
        private const float LookSeconds = 12f;

        private const string Kneel = "kneel";
        private const string Downed = "downed";

        public static bool Handles(string opcode) => opcode is "pose_for_late_join" or "assert_late_join_pose";

        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            if (args.Length != 1 || args[0] is not (Kneel or Downed))
            {
                throw new InvalidOperationException($"{opcode} takes {Kneel} or {Downed}");
            }

            return opcode switch
            {
                "pose_for_late_join" => PoseForLateJoin(args[0], timeoutSeconds),
                "assert_late_join_pose" => AssertPose(args[0]),
                _ => throw new InvalidOperationException($"LateJoinPoseAutomation has no step {opcode}"),
            };
        }

        /// <summary>
        /// Server: waits until no remote client is connected, puts its own body in <paramref name="pose"/> (out of the last
        /// one), and waits for a client to come back. Fails if one came back before the pose was set: it would have seen the
        /// change live, not in the spawn copy.
        /// </summary>
        private static IEnumerator PoseForLateJoin(string pose, float timeoutSeconds)
        {
            yield return Wait(() => RemoteClients() == 0, timeoutSeconds, "pose_for_late_join: the client to leave");

            Entity entity = OwnBody();
            HumanoidBodyStateMachine body = entity.GetComponent<HumanoidBodyStateMachine>();
            Ragdoll ragdoll = entity.GetComponent<Ragdoll>();

            body.SetInteractKneel(pose == Kneel);
            if (pose == Downed)
            {
                yield return DownedAutomation.DownBody(entity.GetComponent<HumanHealthController>(), "pose_for_late_join", timeoutSeconds);
                yield return Wait(() => ragdoll.IsDowned && !ragdoll.IsFallingDowned, timeoutSeconds, "pose_for_late_join: lie Downed");
            }

            if (RemoteClients() != 0)
            {
                throw new InvalidOperationException(
                    $"pose_for_late_join {pose}: the client came back before the pose was set; lengthen its wait before reconnect");
            }

            TestSignal.Emit(entity, "LateJoinPoseSet", pose);
            float backAt = -1f;
            yield return Wait(() =>
            {
                // Shock wears off in about 7 s and the body stands up: hold it down until the client has had its look.
                if (pose == Downed)
                {
                    DragAutomation.KeepDown(entity.GetComponent<HumanHealthController>());
                }

                if (backAt < 0f && RemoteClients() > 0)
                {
                    backAt = Time.time;
                }

                return backAt >= 0f && (pose != Downed || Time.time - backAt > LookSeconds);
            }, timeoutSeconds, "pose_for_late_join: the client to come back");
        }

        /// <summary>
        /// Client: the host's body (owned, not by this client) shows <paramref name="pose"/> in its Animator within
        /// <see cref="SettleSeconds"/>: the loop state, not only the parameter that leads to it.
        /// </summary>
        private static IEnumerator AssertPose(string pose)
        {
            HumanoidBodyStateMachine body = null;
            yield return Wait(() => (body = HostBody()) != null, SettleSeconds, $"assert_late_join_pose {pose}: the host's body");

            Animator animator = body.GetComponent<Animator>();
            Ragdoll ragdoll = body.GetComponent<Ragdoll>();
            Func<bool> shown = pose switch
            {
                Kneel => () => body.Snapshot.InteractKneel && InState(animator, "Interact Kneel"),
                _ => () => ragdoll.IsDowned && !ragdoll.IsFallingDowned && !ragdoll.IsKnockedDown
                    && InState(animator, DownedAnimation.CrawlState),
            };

            float start = Time.time;
            while (!shown())
            {
                if (Time.time - start > SettleSeconds)
                {
                    throw new TimeoutException($"assert_late_join_pose {pose}: after {SettleSeconds}s the host's body shows "
                        + $"state {body.Snapshot.State}, kneel {body.Snapshot.InteractKneel}, presentation {ragdoll.Presentation}, "
                        + $"animator {(animator != null && animator.enabled ? "on" : "off")} in {States(animator)}");
                }

                yield return null;
            }

            TestSignal.Emit(body, "LateJoinPoseShown", pose);
        }

        private static bool InState(Animator animator, params string[] names)
        {
            if (animator == null || !animator.enabled)
            {
                return false;
            }

            for (int layer = 0; layer < animator.layerCount; layer++)
            {
                AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(layer);
                if (names.Any(info.IsName))
                {
                    return true;
                }
            }

            return false;
        }

        private static string States(Animator animator)
        {
            if (animator == null || !animator.enabled)
            {
                return "-";
            }

            return string.Join(", ", Enumerable.Range(0, animator.layerCount)
                .Select(layer => $"{animator.GetLayerName(layer)}:{animator.GetCurrentAnimatorStateInfo(layer).shortNameHash}"));
        }

        /// <summary>The body a remote player owns: the host's, for the rejoined client (its own may wait to be reclaimed).</summary>
        private static HumanoidBodyStateMachine HostBody() =>
            SubSystems.Get<EntitySubSystem>().SpawnedPlayers
                .Where(player => player != null)
                .Select(player => player.GetComponent<HumanoidBodyStateMachine>())
                .FirstOrDefault(b => b != null && b.Owner.IsValid && !b.IsOwner);

        private static int RemoteClients() =>
            InstanceFinder.ServerManager.Clients.Values.Count(connection => !connection.IsLocalClient);


        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
                throw new InvalidOperationException("pose_for_late_join: the host has no body");
            return entity;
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
