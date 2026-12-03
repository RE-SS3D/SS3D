using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using System;
using System.Collections;
using System.Text;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:ragdoll-observer: the server collapses one client's body, and both the server and a second
    /// client measure how smoothly that body falls as they see it. The owner simulates its ragdoll and sends the
    /// bones; a body whose bones arrive a few times a second moves in jumps, with still frames between, and one whose root
    /// turns under its bones swings across the floor while the two interpolate apart.
    /// </summary>
    public static class RagdollObserverAutomation
    {
        /// <summary>The aim pitch the client to be collapsed sends, so the server knows which body (degrees).</summary>
        private const float VictimPitch = -41f;
        /// <summary>The aim pitch the watching client sends once it watches, so the server waits for it (degrees).</summary>
        private const float ObserverPitch = -29f;
        /// <summary>How long after the pose first changes the fall is watched: past the roll a collapse ends in.</summary>
        private const float SampleSeconds = 1.5f;
        /// <summary>How long the pose must keep moving: a collapse from standing is still falling then.</summary>
        private const float ShareSeconds = 0.6f;
        /// <summary>Faster than a collapsing head moves (the server saw about 4 m/s at most) (m/s).</summary>
        private const float MaxHeadSpeed = 8f;
        /// <summary>The most the root may turn in a frame while ragdolled: it turns once, for the get-up (degrees).</summary>
        private const float MaxRootTurn = 2f;
        /// <summary>A frame whose pose moved less than this counts as still (metres).</summary>
        private const float StillStep = 0.0005f;
        /// <summary>The share of frames the pose must move in while the body falls.</summary>
        private const float MinMovingShare = 0.6f;

        public static bool Handles(string opcode) =>
            opcode is "offer_ragdoll" or "watch_remote_ragdoll" or "collapse_offered" or "recover_offered";

        public static IEnumerator Run(string opcode, float timeoutSeconds) => opcode switch
        {
            "offer_ragdoll" => Offer(VictimPitch),
            "watch_remote_ragdoll" => WatchRemote(timeoutSeconds),
            "collapse_offered" => CollapseOffered(timeoutSeconds),
            "recover_offered" => RecoverOffered(timeoutSeconds),
            _ => throw new InvalidOperationException($"RagdollObserverAutomation has no step {opcode}"),
        };

        /// <summary>Client: tells the server, through the owned body's aim pitch, that it is the body to collapse.</summary>
        private static IEnumerator Offer(float pitch)
        {
            Entity own = OwnBody();
            own.GetComponent<HumanoidBodyStateMachine>().SubmitAim(own.transform.eulerAngles.y, pitch);
            yield break;
        }

        /// <summary>
        /// Client: tells the server it watches, then waits for another client's body to ragdoll and measures its fall here.
        /// </summary>
        private static IEnumerator WatchRemote(float timeoutSeconds)
        {
            yield return Offer(ObserverPitch);
            Entity own = OwnBody();
            Ragdoll fallen = null;
            float start = Time.time;
            while (fallen == null)
            {
                foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
                {
                    if (player != null && player != own && player.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
                    {
                        fallen = ragdoll;
                    }
                }

                if (fallen == null && Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException("watch_remote_ragdoll: no other body collapsed");
                }

                yield return null;
            }

            yield return MeasureFall(fallen, "client", timeoutSeconds);
        }

        /// <summary>Server: collapses the offered body once the watcher is ready, and measures the fall as the server sees it.</summary>
        private static IEnumerator CollapseOffered(float timeoutSeconds)
        {
            Ragdoll victim = null;
            bool watched = false;
            float start = Time.time;
            while (victim == null || !watched)
            {
                foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
                {
                    HumanoidBodyStateMachine body = player != null && !player.IsOwner ? player.GetComponent<HumanoidBodyStateMachine>() : null;
                    if (body == null)
                    {
                        continue;
                    }

                    if (Mathf.Abs(body.AimPitch - VictimPitch) < 0.5f)
                    {
                        victim = player.GetComponent<Ragdoll>();
                    }
                    else if (Mathf.Abs(body.AimPitch - ObserverPitch) < 0.5f)
                    {
                        watched = true;
                    }
                }

                if ((victim == null || !watched) && Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"collapse_offered: victim {(victim != null)}, watcher {watched}");
                }

                yield return null;
            }

            victim.ServerSetPresentation(BodyPresentationState.Collapsed);
            yield return MeasureFall(victim, "server", timeoutSeconds);
        }

        /// <summary>Server: stands the collapsed body back up.</summary>
        private static IEnumerator RecoverOffered(float timeoutSeconds)
        {
            foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (player != null && player.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
                {
                    ragdoll.ServerRecover();
                }
            }

            yield break;
        }

        /// <summary>
        /// Samples the body every frame from its pose's first change (the head as seen from the root) for
        /// <see cref="SampleSeconds"/>. Fails when the pose held still in too many frames of the fall's first
        /// <see cref="ShareSeconds"/> (the bones arrived in jumps; the root syncs every tick and carries the hips along even
        /// while the bones wait), or when the head moved faster than <see cref="MaxHeadSpeed"/> on screen (the root and the
        /// bones arrived out of step), or when the root turned more than <see cref="MaxRootTurn"/> in a frame (a turn the
        /// bones undo on the owner swings the body on every other peer).
        /// </summary>
        private static IEnumerator MeasureFall(Ragdoll ragdoll, string viewer, float timeoutSeconds)
        {
            Transform root = ragdoll.transform;
            Transform head = ragdoll.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
            Vector3 Pose() => root.InverseTransformPoint(head.position);

            Vector3 rest = Pose();
            float start = Time.time;
            while ((Pose() - rest).sqrMagnitude < StillStep * StillStep)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"ragdoll fall ({viewer}): the pose never changed");
                }

                yield return null;
            }

            StringBuilder trace = new();
            int frames = 0;
            int moving = 0;
            int longestStill = 0;
            int still = 0;
            float maxSpeed = 0f;
            float maxTurn = 0f;
            float lastYaw = root.eulerAngles.y;
            Vector3 lastPose = Pose();
            Vector3 lastHead = head.position;
            float sampleStart = Time.time;
            while (Time.time - sampleStart < SampleSeconds)
            {
                yield return null;
                Vector3 pose = Pose();
                float step = Vector3.Distance(pose, lastPose);
                float worldStep = Vector3.Distance(head.position, lastHead);
                lastPose = pose;
                lastHead = head.position;
                maxTurn = Mathf.Max(maxTurn, Mathf.Abs(Mathf.DeltaAngle(lastYaw, root.eulerAngles.y)));
                lastYaw = root.eulerAngles.y;
                maxSpeed = Mathf.Max(maxSpeed, worldStep / Mathf.Max(Time.deltaTime, 0.001f));
                trace.Append(Mathf.RoundToInt(worldStep * 1000f)).Append(' ');
                if (Time.time - sampleStart > ShareSeconds)
                {
                    continue;
                }

                frames++;
                if (step >= StillStep)
                {
                    moving++;
                    still = 0;
                }
                else
                {
                    longestStill = Mathf.Max(longestStill, ++still);
                }
            }

            float share = frames > 0 ? (float)moving / frames : 0f;
            string report = $"{viewer}: pose moved in {moving}/{frames} frames ({share:P0}) of the first {ShareSeconds:F1} s, "
                + $"longest still run {longestStill} frames; head top speed {maxSpeed:F1} m/s; root turned up to {maxTurn:F1}° a frame; head steps in mm: {trace}";
            TestSignal.Emit(ragdoll, "RagdollFallMeasured", report);
            if (share < MinMovingShare || maxSpeed > MaxHeadSpeed || maxTurn > MaxRootTurn)
            {
                throw new InvalidOperationException($"ragdoll fall judders as the {report}");
            }
        }

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
            {
                throw new InvalidOperationException("No owned body");
            }

            return entity;
        }
    }
}
