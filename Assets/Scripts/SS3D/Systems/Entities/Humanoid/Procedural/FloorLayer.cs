using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Downed (Phase 4, decisions 24, 25, 29, 31–33, 37), as <c>Ragdoll.Downed</c> presents it, from poses captured from the
    /// twin. A standing body that goes Downed falls by its gait (<see cref="ProceduralBodyState.GaitSpeed"/>,
    /// <see cref="DownedAnimation.FallFor"/>), cross-fading in over <see cref="ProceduralBodySettings.FallBlendInSeconds"/>; the
    /// fall's captured travel is handed out frame by frame (<see cref="TakeRootTravel"/>) for whatever moves the root to apply. At
    /// its end the bones blend over 0.5 s into the lying pose, on the belly whichever way the body landed, the root moved and
    /// turned so the pose lands where the body is, as <c>RagdollPoseBlend</c> does (<see cref="TakeRootShift"/>); the poser eases
    /// every such blend and carries the body's motion into it. Lying, it crawls: the captured crawl loop, its clock by the
    /// distance covered (and by turning, no faster than <see cref="ProceduralBodySettings.CrawlMaxPlayRate"/>), mixed with the
    /// still pose by speed. Standing up blends into the get-up for its facing, plays it (at the game's 2.5×,
    /// captured so), and hands control back at 80%, the stance taking over across the rest while the feet plant where the
    /// get-up leaves them. Lying and crawling, the body follows the floor (probes under the hips and chest). With a one-handed
    /// gun and an aim, the gun arm reaches toward the aim from the lying pose and the head looks. A ragdoll (Collapsed or Dead,
    /// decisions 29 and 38) holds the bones: the body shows them as the ragdoll left them that frame, and recovering blends from that
    /// pose into the get-up for the hips' facing, or into lying when the body is still Downed, as <c>Ragdoll.BonesReset</c> does.
    /// This layer follows the presentation through those states (<see cref="Timeline"/>), starting each one and moving the
    /// root for it; <see cref="Poser"/> and <see cref="ProneAim"/> draw them.
    /// </summary>
    internal sealed class FloorLayer
    {
        private Vector3 _floorLastRoot;
        private float _floorLastYaw;
        private Vector3 _pendingRootTravel;
        private Vector3 _pendingRootShift;
        private float _pendingRootTurn;
        private bool _hasPendingRootShift;

        /// <summary>The floor's phase and clocks.</summary>
        public FloorTimeline Timeline { get; } = new();

        public FloorPoser Poser { get; } = new();

        public ProneAimLayer ProneAim { get; } = new();

        /// <summary>The root travel the body asks for since the last call (a fall's), world space.</summary>
        public Vector3 TakeRootTravel()
        {
            Vector3 travel = _pendingRootTravel;
            _pendingRootTravel = Vector3.zero;
            return travel;
        }

        /// <summary>How the body moved its root itself since the last call (world shift, turn about up); false when it did not.</summary>
        public bool TakeRootShift(out Vector3 shift, out float turn)
        {
            shift = _pendingRootShift;
            turn = _pendingRootTurn;
            bool had = _hasPendingRootShift;
            _pendingRootShift = Vector3.zero;
            _pendingRootTurn = 0f;
            _hasPendingRootShift = false;
            return had;
        }

        /// <summary>Stands the body straight up with no get-up (a restart).</summary>
        public void Reset()
        {
            Timeline.Reset();
            ProneAim.Drop();
            Poser.Turn.Reset();
            _pendingRootTravel = Vector3.zero;
            _pendingRootShift = Vector3.zero;
            _pendingRootTurn = 0f;
            _hasPendingRootShift = false;
        }

        /// <summary>
        /// Follows the presentation, runs the floor clocks and hands out the fall's travel (before the pose is built). True on
        /// the frame a get-up gives the feet back to the gait.
        /// </summary>
        public bool Update(ProceduralFrame frame, float dt)
        {
            frame.Bones.Ensure(frame.Rig);
            Poser.EnsureArrays(frame);
            Poser.Observe(frame, dt);
            Transform root = frame.Root;
            ProceduralPresentation presentation = frame.State.Presentation;
            if (Timeline.TrySeeFirst(presentation))
            {
                _floorLastRoot = root.position;
                _floorLastYaw = root.eulerAngles.y;
                // A body that starts Downed (a late joiner) snaps to lying, as the game's does; one that starts ragdolled lies as the ragdoll does.
                if (IsRagdolled(presentation))
                {
                    GoRagdolled();
                }
                else if (presentation == ProceduralPresentation.Downed && Timeline.Phase == ProceduralFloorPhase.None)
                {
                    Timeline.LieDown();
                }
            }
            else if (Timeline.TrySeeChange(presentation))
            {
                OnPresentationChanged(frame, presentation);
            }

            Vector3 step = root.position - _floorLastRoot;
            step.y = 0f;
            float turn = Mathf.DeltaAngle(_floorLastYaw, root.eulerAngles.y);
            _floorLastRoot = root.position;
            _floorLastYaw = root.eulerAngles.y;

            bool started = Timeline.TakeStartedThisFrame();
            bool handBack = false;
            switch (Timeline.Phase)
            {
                case ProceduralFloorPhase.Falling:
                    if (!started)
                    {
                        TickFall(frame, dt);
                    }

                    break;
                case ProceduralFloorPhase.BlendingDown:
                case ProceduralFloorPhase.BlendingUp:
                    Timeline.TickBlend(dt);
                    break;
                case ProceduralFloorPhase.Lying:
                    TickLying(frame, dt, step.magnitude, turn);
                    break;
                case ProceduralFloorPhase.GettingUp:
                    handBack = Timeline.TickGetUp(dt);
                    break;
                case ProceduralFloorPhase.Ragdolled:
                    Poser.CaptureRagdoll(frame);
                    break;
            }

            Timeline.UpdateFollow();
            return handBack;
        }

        /// <summary>
        /// Writes the floor pose over everything the body did this frame, by the timeline's weight (a ragdoll's pose whole),
        /// then the prone aim.
        /// </summary>
        public void Apply(ProceduralFrame frame, float dt)
        {
            if (Timeline.Phase == ProceduralFloorPhase.Ragdolled)
            {
                Poser.WriteRagdoll(frame);
                ProneAim.Clear();
                return;
            }

            if (Timeline.Phase == ProceduralFloorPhase.None || Timeline.Weight <= 0f)
            {
                ProneAim.Drop();
                return;
            }

            Poser.Pose(frame, Timeline, dt);
            ProneAim.Apply(frame, Timeline.Phase == ProceduralFloorPhase.Lying, Timeline.Weight, dt);
        }

        private static bool IsRagdolled(ProceduralPresentation presentation) =>
            presentation == ProceduralPresentation.Collapsed || presentation == ProceduralPresentation.Dead;

        private void OnPresentationChanged(ProceduralFrame frame, ProceduralPresentation presentation)
        {
            if (IsRagdolled(presentation))
            {
                if (Timeline.Phase != ProceduralFloorPhase.Ragdolled)
                {
                    GoRagdolled();
                }

                return;
            }

            bool down = presentation == ProceduralPresentation.Downed;
            switch (Timeline.Phase)
            {
                case ProceduralFloorPhase.Ragdolled:
                    // Recovering blends from the ragdoll's pose as the bones hold it now (the game's bone blend captures the same):
                    // into lying for the hips' facing while still Downed, else into the get-up for it. The joints' stretch eases out
                    // over the blend too.
                    frame.Bones.Record(frame.Rig);
                    Poser.HoldPositions(frame);
                    BeginBlend(frame, down ? ProceduralFloorPhase.BlendingDown : ProceduralFloorPhase.BlendingUp, down);
                    Timeline.MarkFromRagdoll();
                    break;
                case ProceduralFloorPhase.None:
                    if (down)
                    {
                        StartFall(frame);
                    }

                    break;
                case ProceduralFloorPhase.Falling:
                case ProceduralFloorPhase.BlendingDown:
                case ProceduralFloorPhase.Lying:
                    if (!down)
                    {
                        // Leaving Downed stands up from wherever the body is, with the get-up for its facing.
                        BeginBlend(frame, ProceduralFloorPhase.BlendingUp, false);
                    }

                    break;
                case ProceduralFloorPhase.BlendingUp:
                case ProceduralFloorPhase.GettingUp:
                    if (down)
                    {
                        // Mid get-up: back down from the current pose.
                        BeginBlend(frame, ProceduralFloorPhase.BlendingDown, true);
                    }

                    break;
            }
        }

        /// <summary>
        /// A ragdoll takes the body (decision 29): the floor pose stops (a fall, a blend, lying, a get-up) and the body shows the
        /// bones as the ragdoll leaves them each frame. The gait and the layers under it keep running unseen; the get-up plants the
        /// feet afresh where it leaves them.
        /// </summary>
        private void GoRagdolled()
        {
            Timeline.GoRagdolled();
            Poser.ResetTilt();
            Poser.Turn.Reset();
            _pendingRootTravel = Vector3.zero;
        }

        /// <summary>The fall for the gait, cross-fading in from the pose the body last showed, as the controller's fall states do.</summary>
        private void StartFall(ProceduralFrame frame)
        {
            DownedAnimation.Clip clip = DownedAnimation.FallFor(frame.State.GaitSpeed);
            if (!frame.Prepared.TryPrepare(frame, clip.StateName, out PreparedAction fall))
            {
                // Nothing captured: straight to lying.
                Timeline.LieDown();
                return;
            }

            Poser.HoldPose(frame);
            Poser.BlendFrom(frame.Bones.FinalHipsPosition, frame.Bones.FinalHipsRotation);
            Timeline.StartFall(fall, frame.Bones.HasFinalPose);
        }

        private void TickFall(ProceduralFrame frame, float dt)
        {
            if (Timeline.FallEnded)
            {
                // The game sees the fall's end a frame after the Animator reached it, then blends the held last pose into lying.
                BeginBlend(frame, ProceduralFloorPhase.BlendingDown, true);
                return;
            }

            HumanoidAction source = Timeline.OneShot.Source;
            float before = Timeline.AdvanceFall(dt, frame.Body.FallBlendInSeconds);
            if (source.HasRootPath && !frame.OverAnimator)
            {
                // The whole of the fall's root motion from its first frame: the controller's cross-fade out of Empty Override (which
                // has none) does not scale it down (measured on the twin).
                Vector3 local = source.RootTravelAt(Timeline.Clock) - source.RootTravelAt(before);
                Vector3 world = frame.Root.rotation * local;
                world.y = 0f;
                _pendingRootTravel += world;
            }
        }

        /// <summary>
        /// Holds the pose the body shows and blends it over 0.5 s into a target's first frame, as <c>Ragdoll.BonesReset</c> does: into
        /// lying on the belly (a body that lands face up rolls over in the blend) or into the get-up for the hips' facing. The root
        /// moves (and, into lying, turns) so the frame lands where the body is.
        /// </summary>
        private void BeginBlend(ProceduralFrame frame, ProceduralFloorPhase phase, bool intoDowned)
        {
            Timeline.ForgetRagdoll();
            // The blend starts from the pose as shown, the hips' trail and the spine's bend in it.
            Poser.Turn.Reset();
            Transform root = frame.Root;
            // The pose the body shows now, held: its hips as the floor pose placed them before tilting them onto the floor.
            bool wasFollowing = Timeline.Phase == ProceduralFloorPhase.Lying;
            Vector3 hipsWorld = wasFollowing ? root.TransformPoint(Poser.ShownHips) : frame.Bones.FinalHipsWorldPosition;
            Quaternion hipsWorldRotation = wasFollowing ? root.rotation * Poser.ShownHipsRotation : frame.Bones.FinalHipsWorldRotation;
            Vector3 targetHips;
            Quaternion targetHipsRotation;
            if (intoDowned)
            {
                // Into lying from a fall, a ragdoll or a get-up the body is not crawling (the controller is off): the still pose.
                if (!Poser.TrySampleLyingTarget(frame, out targetHips, out targetHipsRotation))
                {
                    Timeline.LieDown();
                    return;
                }

                Timeline.TargetLying();
            }
            else
            {
                GetUpAnimation.Clip clip = GetUpAnimation.For((hipsWorldRotation * Vector3.forward).y < 0f);
                if (!frame.Prepared.TryPrepare(frame, clip.StateName, out PreparedAction getUp))
                {
                    Timeline.StandStraightUp();
                    return;
                }

                Timeline.TargetGetUp(getUp);
                Poser.SampleGetUpTarget(frame, getUp, out targetHips, out targetHipsRotation);
            }

            Poser.HoldPose(frame);
            FloorTimeline.AlignRootToFrame(root.position, root.rotation, hipsWorld, hipsWorldRotation * Vector3.up, targetHips, targetHipsRotation,
                intoDowned, out Vector3 rootPosition, out Quaternion rootRotation);
            MoveRoot(frame, rootPosition, rootRotation);
            Poser.BlendFrom(Quaternion.Inverse(root.rotation) * (hipsWorld - root.position), Quaternion.Inverse(root.rotation) * hipsWorldRotation);
            Poser.BlendTo(targetHips, targetHipsRotation);
            Timeline.StartBlend(phase);
        }

        private void TickLying(ProceduralFrame frame, float dt, float distance, float turnDegrees)
        {
            ProceduralBodySettings body = frame.Body;
            // Crawling or pulled round on a rope, the hips trail the turn and the spine leads it.
            Poser.Turn.Advance(turnDegrees, dt, body.LyingTurnFollowSeconds, body.LyingMaxTurnLag);
            bool holds = frame.State.Dragged || ProneAimLayer.IsWanted(frame.Combat);
            if (holds)
            {
                // Pulled along and turned by someone else, or turning to a prone aim (decision 37): none of that is the body crawling,
                // and the lying pose holds still.
                distance = 0f;
                turnDegrees = 0f;
            }

            float target = holds
                ? 0f
                : FloorTimeline.CrawlWeightFor(frame.Motion.Velocity.magnitude, frame.Motion.YawRate, body.CrawlSpeed, body.CrawlTurnRadius);
            if (Timeline.CrawlWeight <= 0f && target > 0f)
            {
                // Setting off: the crawl starts at its frame nearest the still pose, and the body goes into it in a wave.
                Timeline.StartCrawlAt(Poser.CrawlStartTime(frame));
            }

            Timeline.LieFaceDown(target, body.CrawlStartSeconds, dt, frame.State.Dragged);
            if (frame.Prepared.TryPrepare(frame, FloorTimeline.DownedCrawlActionName, out PreparedAction crawl))
            {
                Timeline.Crawl(distance, turnDegrees, body.CrawlSpeed, body.CrawlTurnRadius, crawl.Source.Length, dt * body.CrawlMaxPlayRate);
            }
        }

        /// <summary>Moves the root to line a frame up (a teleport the gait must not read as speed) and records it for the root's mover.</summary>
        private void MoveRoot(ProceduralFrame frame, Vector3 position, Quaternion rotation)
        {
            if (frame.OverAnimator)
            {
                // In the game Ragdoll moves the root for its own bone blend (RagdollPoseBlend.Begin) the same frame: the
                // blend starts from the root it left.
                return;
            }

            Transform root = frame.Root;
            Vector3 shift = position - root.position;
            float turn = Mathf.DeltaAngle(root.eulerAngles.y, rotation.eulerAngles.y);
            if (shift.sqrMagnitude < 1e-10f && Mathf.Abs(turn) < 1e-4f)
            {
                return;
            }

            root.SetPositionAndRotation(position, rotation);
            _pendingRootShift += shift;
            _pendingRootTurn += turn;
            _hasPendingRootShift = true;
            frame.Motion.MovedTo(position, rotation.eulerAngles.y);
            _floorLastRoot = position;
            _floorLastYaw = rotation.eulerAngles.y;
        }
    }
}
