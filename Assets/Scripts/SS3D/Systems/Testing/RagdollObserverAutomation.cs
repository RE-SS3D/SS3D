#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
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
    /// Automation steps for mppm:ragdoll-observer: the server collapses one client's body, and the server, a second client and
    /// the body's owner measure how smoothly it falls as they see it. The server simulates every ragdoll and sends the pose
    /// (<see cref="BodyTimeline"/>, Documents/architecture/systems/body-network.md Phase 5); a body whose bones arrive a
    /// few times a second moves in jumps, with still frames between, and one whose root turns under its bones swings across
    /// the floor while the two interpolate apart. The server then rolls the body with a blast and drags it with the host's
    /// body, and both clients check through the whole collapse that the hips they show sit where the pose data puts them at
    /// the tick they show (<see cref="TrackHips"/>, Phase 1). Last, the victim reconnects and takes its body back, and the
    /// server collapses it again: both clients must still show the new fall (<see cref="CollapseReclaimed"/>).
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
        /// <summary>The most the shown hips may sit from where the data puts them at the shown tick (metres).</summary>
        private const float MaxHipsError = 0.05f;
        /// <summary>How far the owner's root may move while the server holds it down before its collapse shows (metres).</summary>
        private const float MaxHeldSlide = 0.02f;
        /// <summary>How soon the owner's fall must show from snapshots once its collapse applies: a frame or two (seconds).</summary>
        private const float MaxCollapseSkewSeconds = 0.05f;
        /// <summary>How long the owner watches its root after it gets up, and the most it may jump in a frame (seconds, metres).</summary>
        private const float SettleSeconds = 1.5f;
        private const float MaxGetUpJump = 0.05f;
        /// <summary>The fewest frames shown from snapshots for the hips check to count: about a second at 30 fps.</summary>
        private const int MinHipsFrames = 30;
        /// <summary>The roll: a sideways blast on the lying body (m/s).</summary>
        private const float RollSpeed = 3f;
        /// <summary>The drag: how far the host walks with the body, and how fast (metres, m/s).</summary>
        private const float DragDistance = 2.5f;
        private const float DragSpeed = 1f;

        /// <summary>How soon a viewer must show a collapse from received snapshots (seconds).</summary>
        private const float ShowWithinSeconds = 3f;

        /// <summary>Server: the body <c>collapse_offered</c> collapsed, for <c>collapse_reclaimed</c>.</summary>
        private static Ragdoll Victim;

        /// <summary>The running hips check on this peer, or its result; read by <c>assert_ragdoll_hips</c>.</summary>
        private static HipsTrack Hips;

        private sealed class HipsTrack
        {
            public string Viewer;
            public bool Done;
            public int Frames;
            public float MaxError;
            public double MaxErrorTick;
        }

        public static bool Handles(string opcode) =>
            opcode is "offer_ragdoll" or "watch_remote_ragdoll" or "collapse_offered" or "recover_offered"
                or "roll_offered" or "drag_offered" or "assert_ragdoll_hips" or "collapse_reclaimed"
                or "watch_remote_ragdoll_again" or "watch_own_ragdoll" or "watch_own_ragdoll_again" or "assert_getup_root";

        public static IEnumerator Run(string opcode, float timeoutSeconds) => opcode switch
        {
            "offer_ragdoll" => Offer(VictimPitch),
            "watch_remote_ragdoll" => WatchRemote(timeoutSeconds),
            "collapse_offered" => CollapseOffered(timeoutSeconds),
            "recover_offered" => RecoverOffered(timeoutSeconds),
            "roll_offered" => RollOffered(),
            "drag_offered" => DragOffered(timeoutSeconds),
            "assert_ragdoll_hips" => AssertHips(timeoutSeconds),
            "collapse_reclaimed" => CollapseReclaimed(timeoutSeconds),
            "watch_remote_ragdoll_again" => WatchRemoteAgain(timeoutSeconds),
            "watch_own_ragdoll" => WatchOwn(timeoutSeconds),
            "watch_own_ragdoll_again" => WatchOwnAgain(timeoutSeconds),
            "assert_getup_root" => AssertGetUpRoot(timeoutSeconds),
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

            TrackHips(fallen, "client");
            yield return MeasureFall(fallen, "client", timeoutSeconds);
        }

        /// <summary>
        /// Victim: offers its body, waits for the server to collapse it, and measures its own fall here as the watcher does,
        /// hips included: the server simulates the ragdoll (Phase 5), so the owner shows it from snapshots too.
        /// </summary>
        private static IEnumerator WatchOwn(float timeoutSeconds)
        {
            yield return Offer(VictimPitch);
            Ragdoll own = OwnBody().GetComponent<Ragdoll>();
            yield return WatchOwnCollapseStart(own, timeoutSeconds);
            TrackHips(own, "owner");
            yield return MeasureFall(own, "owner", timeoutSeconds);
        }

        /// <summary>
        /// Victim: from the first reconcile that has its body down on the server until its collapse shows here, the root may
        /// move no more than <see cref="MaxHeldSlide"/> (it doesn't slide along under the server's falling hips), and the fall
        /// must show from snapshots within <see cref="MaxCollapseSkewSeconds"/> of the collapse (Phase 5, P5.2, Decision 27).
        /// </summary>
        private static IEnumerator WatchOwnCollapseStart(Ragdoll own, float timeoutSeconds)
        {
            HumanoidLivingController living = own.GetComponent<HumanoidLivingController>();
            BodyTimeline sync = own.GetComponent<BodyTimeline>();
            Transform root = own.transform;
            int heldFrames = 0;
            Vector3 heldAt = default;
            float slide = 0f;
            float start = Time.time;
            while (!own.IsRagdollPhase)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException("watch_own_ragdoll: the own body never collapsed");
                }

                if (living.HeldDownByServer)
                {
                    heldAt = heldFrames++ == 0 ? root.position : heldAt;
                    slide = Mathf.Max(slide, Vector3.Distance(root.position, heldAt));
                }

                yield return null;
            }

            float collapsedAt = Time.time;
            while (!sync.IsShowingSnapshots && Time.time - collapsedAt < ShowWithinSeconds)
            {
                yield return null;
            }

            float skew = Time.time - collapsedAt;
            string report = $"owner: held by the server's reconcile for {heldFrames} frames, root moved {slide * 100f:F1} cm; "
                + $"fall shown from snapshots {skew * 1000f:F0} ms after the collapse applied";
            TestSignal.Emit(own, "RagdollOwnCollapse", report);
            if (slide > MaxHeldSlide || skew > MaxCollapseSkewSeconds)
            {
                throw new InvalidOperationException($"the owner's collapse is off the server's: {report}");
            }
        }

        /// <summary>Victim, after it reconnected: the server collapses its body again, and it must show the fall from snapshots.</summary>
        private static IEnumerator WatchOwnAgain(float timeoutSeconds)
        {
            Ragdoll own = OwnBody().GetComponent<Ragdoll>();
            yield return WaitKnockedDown(own, "watch_own_ragdoll_again", timeoutSeconds);
            yield return AssertShown(own, "owner");
        }

        /// <summary>
        /// Victim, standing still: once its own get-up gives control back, the server's reconcile takes over its root. The owner
        /// blended its get-up from the same last snapshot as the server, so the root must not jump more than
        /// <see cref="MaxGetUpJump"/> in a frame over the next <see cref="SettleSeconds"/> (Phase 5, P5.3).
        /// </summary>
        private static IEnumerator AssertGetUpRoot(float timeoutSeconds)
        {
            Ragdoll own = OwnBody().GetComponent<Ragdoll>();
            float start = Time.time;
            while (own.IsKnockedDown || own.IsGettingUp)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException("assert_getup_root: the own body never got up");
                }

                yield return null;
            }

            Transform root = own.transform;
            WaitForEndOfFrame endOfFrame = new();
            yield return endOfFrame;
            Vector3 last = root.position;
            float worst = 0f;
            float began = Time.time;
            while (Time.time - began < SettleSeconds)
            {
                yield return endOfFrame;
                worst = Mathf.Max(worst, Vector3.Distance(root.position, last));
                last = root.position;
            }

            string report = $"owner: root jumped up to {worst * 100f:F1} cm a frame over {SettleSeconds:F1} s after its get-up";
            TestSignal.Emit(own, "RagdollGetUpRoot", report);
            if (worst > MaxGetUpJump)
            {
                throw new InvalidOperationException($"the get-up's root disagrees with the server's: {report}");
            }
        }

        private static IEnumerator WaitKnockedDown(Ragdoll ragdoll, string step, float timeoutSeconds)
        {
            float start = Time.time;
            while (!ragdoll.IsKnockedDown)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"{step}: the own body never collapsed");
                }

                yield return null;
            }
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

            Victim = victim;
            victim.ServerSetPresentation(BodyPresentationState.Collapsed);
            // No hips check here: the server simulates the ragdoll, so its pose is the data.
            yield return MeasureFall(victim, "server", timeoutSeconds);
        }

        /// <summary>
        /// Server: waits for the collapsed body's owner to leave and take it back, and collapses it again for both clients to
        /// show from snapshots (<c>watch_own_ragdoll_again</c>, <c>watch_remote_ragdoll_again</c>). Then stands it up.
        /// </summary>
        private static IEnumerator CollapseReclaimed(float timeoutSeconds)
        {
            Ragdoll victim = Victim != null ? Victim : throw new InvalidOperationException("collapse_reclaimed: no collapse_offered first");
            float start = Time.time;
            bool left = false;
            while (!left || !victim.Owner.IsValid)
            {
                left |= !victim.Owner.IsValid;
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"collapse_reclaimed: the owner left {left}, came back {victim.Owner.IsValid}");
                }

                yield return null;
            }

            // The reclaimed client spawns its copy of the body and starts its ticks.
            yield return new WaitForSeconds(2f);
            victim.ServerSetPresentation(BodyPresentationState.Collapsed);
            yield return new WaitForSeconds(ShowWithinSeconds + 1f);
            victim.ServerRecover();
        }

        /// <summary>Client: waits for another body to collapse again, and fails unless this peer shows it from snapshots.</summary>
        private static IEnumerator WatchRemoteAgain(float timeoutSeconds)
        {
            Entity own = OwnBody();
            float start = Time.time;
            while (true)
            {
                foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
                {
                    if (player != null && player != own && player.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
                    {
                        yield return AssertShown(ragdoll, "client");
                        yield break;
                    }
                }

                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException("watch_remote_ragdoll_again: no other body collapsed again");
                }

                yield return null;
            }
        }

        private static IEnumerator AssertShown(Ragdoll ragdoll, string viewer)
        {
            BodyTimeline sync = ragdoll.GetComponent<BodyTimeline>();
            float start = Time.time;
            while (!sync.IsShowingSnapshots)
            {
                if (Time.time - start > ShowWithinSeconds)
                {
                    throw new InvalidOperationException(
                        $"ragdoll after a reconnect ({viewer}): the body collapsed but no snapshot showed in {ShowWithinSeconds:F0} s");
                }

                yield return null;
            }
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

        /// <summary>Server: rolls the collapsed body over with a sideways blast.</summary>
        private static IEnumerator RollOffered()
        {
            Ragdoll fallen = FallenBody();
            fallen.ServerApplyBlast(fallen.transform.right * RollSpeed, knockdown: false);
            yield break;
        }

        /// <summary>
        /// Server: the host's body walks up to the collapsed body, takes it on the rope and walks <see cref="DragDistance"/>
        /// away with it, then lets go. The server pulls the ragdoll after the host (<see cref="BodyDraggable"/>).
        /// </summary>
        private static IEnumerator DragOffered(float timeoutSeconds)
        {
            Ragdoll fallen = FallenBody();
            Entity host = OwnBody();
            BodyDraggable draggable = fallen.GetComponent<BodyDraggable>();
            CharacterController controller = host.GetComponent<CharacterController>();
            Vector3 away = fallen.transform.right;
            Vector3 hips = draggable.BodyPosition;
            Vector3 start = new(hips.x + away.x, host.transform.position.y, hips.z + away.z);
            bool wasEnabled = controller.enabled;
            controller.enabled = false;
            host.transform.SetPositionAndRotation(start, Quaternion.LookRotation(away));
            controller.enabled = wasEnabled;
            yield return null;

            draggable.ServerSetDrag(true, host.transform);
            if (!draggable.Dragged)
            {
                throw new InvalidOperationException("drag_offered: the host could not take the body on the rope");
            }

            float walked = 0f;
            float began = Time.time;
            while (walked < DragDistance)
            {
                if (Time.time - began > timeoutSeconds)
                {
                    throw new TimeoutException($"drag_offered: walked {walked:F2} of {DragDistance} m");
                }

                float step = DragSpeed * Time.deltaTime;
                controller.Move(away * step + Vector3.down * (2f * Time.deltaTime));
                walked += step;
                yield return null;
            }

            yield return new WaitForSeconds(0.5f);
            draggable.ServerSetDrag(false, host.transform);
        }

        /// <summary>
        /// Starts checking, every frame until the body leaves its ragdoll here, that the hips this peer shows sit where the
        /// received data puts them at the tick it shows (<see cref="BodyTimeline.TryGetDataHips"/>), after everything else
        /// that frame has run. That data is the server's pose at that tick. A second writer (the motion stream's root, a layer that poses the bones, a
        /// root move under the body) shows up as an error here. The collapse's ease from where the body stood is allowed for
        /// (<see cref="BodyTimeline.ShownCollapseOffset"/>).
        /// </summary>
        private static void TrackHips(Ragdoll ragdoll, string viewer)
        {
            HipsTrack track = new() { Viewer = viewer };
            Hips = track;
            BodyTimeline sync = ragdoll.GetComponent<BodyTimeline>();
            if (sync == null)
            {
                throw new InvalidOperationException($"ragdoll hips ({viewer}): the body has no BodyTimeline");
            }

            sync.StartCoroutine(Track());

            IEnumerator Track()
            {
                Transform hips = ragdoll.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips);
                WaitForEndOfFrame endOfFrame = new();
                while (ragdoll != null && ragdoll.IsRagdollPhase)
                {
                    yield return endOfFrame;
                    if (ragdoll == null || !sync.IsShowingSnapshots || !sync.TryGetDataHips(sync.ShownTick, out Vector3 data))
                    {
                        continue;
                    }

                    track.Frames++;
                    float error = Vector3.Distance(hips.position, data + sync.ShownCollapseOffset);
                    if (error > track.MaxError)
                    {
                        track.MaxError = error;
                        track.MaxErrorTick = sync.ShownTick;
                    }
                }

                track.Done = true;
            }
        }

        /// <summary>Waits for this peer's hips check to end with the collapse, then fails if the hips ever strayed.</summary>
        private static IEnumerator AssertHips(float timeoutSeconds)
        {
            HipsTrack track = Hips;
            if (track == null)
            {
                throw new InvalidOperationException("assert_ragdoll_hips: no hips check ran here");
            }

            float start = Time.time;
            while (!track.Done)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"assert_ragdoll_hips ({track.Viewer}): the body never got up");
                }

                yield return null;
            }

            string report = $"{track.Viewer}: hips within {track.MaxError * 100f:F1} cm of the data over {track.Frames} frames "
                + $"(worst at tick {track.MaxErrorTick:F1})";
            TestSignal.Emit(null, "RagdollHipsMeasured", report);
            if (track.Frames < MinHipsFrames || track.MaxError > MaxHipsError)
            {
                throw new InvalidOperationException($"ragdoll hips disagree as the {report}");
            }
        }

        private static Ragdoll FallenBody()
        {
            foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (player != null && !player.IsOwner && player.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
                {
                    return ragdoll;
                }
            }

            throw new InvalidOperationException("No collapsed remote body");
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
