using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:dusted (health.md §4): the server dusts its own body as it lies there and then a remote player who
    /// stands. The remote client must see each skeleton in the pose the body had from its first frame, then see it drop, and
    /// find both lying there after it rejoins.
    /// </summary>
    public sealed class DustAutomation : IRemoteProofSteps
    {
        /// <summary>How far a bone may be from the body's as this client last drew it: metres, and degrees.</summary>
        private const float PoseMetres = 0.15f;
        private const float PoseDegrees = 20f;

        /// <summary>Checked for this long: less than it stands for (<see cref="DustCatalog.StandSeconds"/>).</summary>
        private const float StandSeconds = 0.8f;

        /// <summary>How high its hips may be on the floor (metres).</summary>
        private const float LyingMetres = 0.4f;

        /// <summary>
        /// What is compared. The arms tell a body's pose from the prefab's own, and the turn of hands and feet is sent with no pose:
        /// each client takes it over from the body.
        /// </summary>
        private static readonly HumanBodyBones[] Bones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightFoot,
        };

        public bool Handles(string opcode) => opcode is "dust_host_lying" or "dust_client" or "assert_dusting" or "assert_skeletons_lie";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "dust_host_lying" => DustHostLying(timeoutSeconds),
            "dust_client" => DustClient(timeoutSeconds),
            "assert_dusting" when args.Length == 1 && args[0] is "host" or "own" => AssertDusting(args[0] == "own", timeoutSeconds),
            "assert_skeletons_lie" => AssertLie(timeoutSeconds),
            _ => throw new InvalidOperationException($"DustAutomation has no step {opcode} {string.Join(" ", args)}"),
        };

        /// <summary>Server: dusts its own body, lying Downed.</summary>
        private static IEnumerator DustHostLying(float timeoutSeconds)
        {
            Entity person = Person(own: true);
            Ragdoll ragdoll = person.GetComponent<Ragdoll>();
            yield return DownedAutomation.DownBody(person.GetComponent<HumanHealthController>(), "dust_host_lying", timeoutSeconds);
            yield return Wait(() => ragdoll.IsDowned && !ragdoll.IsFallingDowned, timeoutSeconds, "dust_host_lying: lie Downed");

            // The client is a round trip behind.
            yield return new WaitForSeconds(1.5f);
            Dust(person, "HostDusted");
            yield return new WaitForSeconds(6f);
        }

        /// <summary>Server: dusts the remote player, and waits until their client has left, come back, looked and left again.</summary>
        private static IEnumerator DustClient(float timeoutSeconds)
        {
            Dust(Person(own: false), "ClientDusted");
            yield return Wait(() => RemoteClients() == 0, timeoutSeconds, "dust_client: the client to leave");
            TestSignal.Emit(nameof(DustAutomation), "SkeletonsAtRest", Places());
            yield return Wait(() => RemoteClients() > 0, timeoutSeconds, "dust_client: the client to come back");
            yield return Wait(() => RemoteClients() == 0, timeoutSeconds, "dust_client: the client to look and leave");
        }

        private static void Dust(Entity person, string signal)
        {
            if (!person.TryServerDust(out string refusal))
            {
                throw new InvalidOperationException($"{signal}: {refusal}");
            }

            TestSignal.Emit(nameof(DustAutomation), signal, Places());
        }

        /// <summary>
        /// Client: watches a body go, its own or the host's, and compares the skeleton on each frame drawn with the last one drawn of
        /// the body. As the frame is drawn, not in <c>Update</c>: an Animator left on would pose the bones after that.
        /// </summary>
        private static IEnumerator AssertDusting(bool own, float timeoutSeconds)
        {
            Entity person = null;
            yield return Wait(() => (person = Person(own)) != null, timeoutSeconds, "assert_dusting: the body");
            Animator body = person.GetComponent<Animator>();
            HashSet<HumanSkeleton> known = new(Skeletons());
            (Vector3 At, Quaternion Turn)[] were = Pose(body);
            HumanSkeleton skeleton = null;
            float since = 0f;
            int frames = 0;
            int wrong = 0;
            float metres = 0f;
            float degrees = 0f;
            bool ash = false;
            string first = string.Empty;

            void Look()
            {
                skeleton = skeleton != null ? skeleton : Skeletons().FirstOrDefault(found => !known.Contains(found));
                if (skeleton == null)
                {
                    were = Pose(body);
                    return;
                }

                since += frames > 0 ? Time.deltaTime : 0f;
                if (since > StandSeconds)
                {
                    return;
                }

                (Vector3 At, Quaternion Turn)[] stands = Pose(skeleton.GetComponent<Animator>());
                float off = stands.Zip(were, (bone, was) => Vector3.Distance(bone.At, was.At)).Max();
                float turned = stands.Zip(were, (bone, was) => Quaternion.Angle(bone.Turn, was.Turn)).Max();
                if (off > PoseMetres || turned > PoseDegrees)
                {
                    wrong++;
                    first = first.Length > 0 ? first : $", first on frame {frames}: {off:F2} m, {turned:F0} degrees";
                }

                metres = Mathf.Max(metres, off);
                degrees = Mathf.Max(degrees, turned);
                ash |= SceneManager.GetActiveScene().GetRootGameObjects().Any(made => made.TryGetComponent(out DustAway _));
                frames++;
            }

            UnityEngine.Application.onBeforeRender += Look;
            try
            {
                yield return Wait(() => since > StandSeconds, timeoutSeconds, "assert_dusting: a skeleton");
            }
            finally
            {
                UnityEngine.Application.onBeforeRender -= Look;
            }

            string seen = $"{(own ? "own" : "host")}: {frames} frames, {wrong} wrong{first}; worst {metres:F2} m, {degrees:F0} degrees; ash {ash}";
            TestSignal.Emit(nameof(DustAutomation), "SkeletonStood", seen);
            if (wrong > 0 || !ash)
            {
                throw new InvalidOperationException($"assert_dusting: {seen}");
            }

            yield return Wait(() => Height(skeleton) < LyingMetres, 3f, "assert_dusting: the skeleton to drop");
        }

        /// <summary>Client, after rejoining: both skeletons are there and lie on the floor, rather than standing in their prefab's pose.</summary>
        private static IEnumerator AssertLie(float timeoutSeconds)
        {
            yield return Wait(() => Skeletons().Count() == 2, timeoutSeconds, "assert_skeletons_lie: both skeletons");
            yield return new WaitForSeconds(1f);
            TestSignal.Emit(nameof(DustAutomation), "SkeletonsLie", Places());
            if (Skeletons().Any(skeleton => Height(skeleton) > LyingMetres))
            {
                throw new InvalidOperationException($"assert_skeletons_lie: {Places()}");
            }
        }

        private static (Vector3 At, Quaternion Turn)[] Pose(Animator body) => Array.ConvertAll(Bones, bone =>
        {
            Transform at = body.GetBoneTransform(bone);
            return (at.position, at.rotation);
        });

        private static float Height(HumanSkeleton skeleton) => skeleton.Hips.position.y - skeleton.transform.position.y;

        private static string Places() => string.Join(", ", Skeletons().Select(skeleton => $"hips at {skeleton.Hips.position}"));

        /// <summary>The player's body this process owns, or the other one's; null without one.</summary>
        private static Entity Person(bool own) => SubSystems.Get<EntitySubSystem>().SpawnedPlayers
            .FirstOrDefault(entity => entity != null && entity.IsOwner == own && entity.TryGetComponent(out HumanHealthController _));

        /// <summary>The skeletons this process knows of.</summary>
        private static IEnumerable<HumanSkeleton> Skeletons()
        {
            IReadOnlyDictionary<int, NetworkObject> spawned = InstanceFinder.IsServerStarted
                ? InstanceFinder.ServerManager.Objects.Spawned : InstanceFinder.ClientManager.Objects.Spawned;
            return spawned.Values.Select(one => one != null ? one.GetComponent<HumanSkeleton>() : null).Where(skeleton => skeleton != null);
        }

        private static int RemoteClients() => InstanceFinder.ServerManager.Clients.Values.Count(connection => !connection.IsLocalClient);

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
