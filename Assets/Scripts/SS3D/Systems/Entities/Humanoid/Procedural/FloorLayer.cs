using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Downed (Phase 4, decisions 24, 25, 29, 31–33, 37), as <c>Ragdoll.Downed</c> presents it, from poses captured from the
    /// twin. A standing body that goes Downed falls by its gait (<see cref="ProceduralBodyState.GaitSpeed"/>,
    /// <see cref="DownedAnimation.FallFor"/>), cross-fading in over 0.15 s; the fall's captured travel is handed out frame by
    /// frame (<see cref="TakeRootTravel"/>) for whatever moves the root to apply. At its end the bones blend over 0.5 s into the
    /// lying pose for the way the hips face, the root moved (and, lying down, turned) so the pose lands where the body is, as
    /// <c>RagdollPoseBlend</c> does (<see cref="TakeRootShift"/>). Face down it crawls: the captured crawl loop, its clock by the
    /// distance covered (and by turning), mixed with the still pose by speed. Face up it lies still until it moves, then rolls
    /// onto its belly over the same blend. Standing up blends into the get-up for its facing, plays it (at the game's 2.5×,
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
                    Timeline.LieDown(false, true);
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
                case ProceduralFloorPhase.Rolling:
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
                case ProceduralFloorPhase.Rolling:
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
            _pendingRootTravel = Vector3.zero;
        }

        /// <summary>The fall for the gait, cross-fading in from the pose the body last showed, as the controller's fall states do.</summary>
        private void StartFall(ProceduralFrame frame)
        {
            DownedAnimation.Clip clip = DownedAnimation.FallFor(frame.State.GaitSpeed);
            if (!frame.Prepared.TryPrepare(frame, clip.StateName, out PreparedAction fall))
            {
                // Nothing captured: straight to lying.
                Timeline.LieDown(false, true);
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
            float before = Timeline.AdvanceFall(dt);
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
        /// lying (by the hips' facing; a face-up body that crawls rolls onto its belly) or into the get-up for the hips' facing. The root
        /// moves (and, into lying, turns) so the frame lands where the body is.
        /// </summary>
        private void BeginBlend(ProceduralFrame frame, ProceduralFloorPhase phase, bool intoDowned)
        {
            Timeline.ForgetRagdoll();
            Transform root = frame.Root;
            // The pose the body shows now, held: its hips as the floor pose placed them before tilting them onto the floor.
            bool wasFollowing = Timeline.Phase == ProceduralFloorPhase.Lying || Timeline.Phase == ProceduralFloorPhase.Rolling;
            Vector3 hipsWorld = wasFollowing ? root.TransformPoint(Poser.ShownHips) : frame.Bones.FinalHipsWorldPosition;
            Quaternion hipsWorldRotation = wasFollowing ? root.rotation * Poser.ShownHipsRotation : frame.Bones.FinalHipsWorldRotation;
            bool facingDown = (hipsWorldRotation * Vector3.forward).y < 0f;
            bool rolling = phase == ProceduralFloorPhase.Rolling;
            Vector3 targetHips;
            Quaternion targetHipsRotation;
            if (intoDowned || rolling)
            {
                bool faceUp = !rolling && !facingDown;
                // Into lying from a fall or a get-up the body is not crawling (the controller is off; what moves it is the fall's
                // travel): the still pose. A roll goes to the crawl as the body is moving.
                float crawl = rolling
                    ? FloorTimeline.CrawlWeightFor(frame.Motion.Velocity.magnitude, frame.Motion.YawRate, frame.Body.CrawlSpeed, frame.Body.CrawlTurnRadius)
                    : 0f;
                Timeline.AimCrawl(crawl);
                if (!Poser.TrySampleLyingTarget(frame, faceUp, crawl, out targetHips, out targetHipsRotation))
                {
                    Timeline.LieDown(faceUp, true);
                    return;
                }

                Timeline.TargetLying(faceUp);
            }
            else
            {
                GetUpAnimation.Clip clip = GetUpAnimation.For(facingDown);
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
                intoDowned || rolling, out Vector3 rootPosition, out Quaternion rootRotation);
            MoveRoot(frame, rootPosition, rootRotation);
            Poser.BlendFrom(Quaternion.Inverse(root.rotation) * (hipsWorld - root.position), Quaternion.Inverse(root.rotation) * hipsWorldRotation);
            Poser.BlendTo(targetHips, targetHipsRotation);
            Timeline.StartBlend(phase);
        }

        private void TickLying(ProceduralFrame frame, float dt, float distance, float turnDegrees)
        {
            if (frame.State.Dragged)
            {
                // Pulled along and turned by someone else: none of that is the body crawling.
                distance = 0f;
                turnDegrees = 0f;
            }

            if (Timeline.FaceUp)
            {
                // Face up, the body lies still until it moves; then it rolls onto its belly (the controller waits for the roll).
                // Turning alone does not (the game's WantsToCrawl asks for movement).
                if (distance > 0.0005f)
                {
                    BeginBlend(frame, ProceduralFloorPhase.Rolling, false);
                    return;
                }

                // Dragged, the lying loop holds where it is: the loose limbs move it instead.
                Timeline.LieFaceUp(frame.State.Dragged ? 0f : dt);
                return;
            }

            ProceduralBodySettings body = frame.Body;
            // A prone aim holds the lying pose still (decision 37), turning or not.
            float target = ProneAimLayer.IsWanted(frame.Combat) || frame.State.Dragged
                ? 0f
                : FloorTimeline.CrawlWeightFor(frame.Motion.Velocity.magnitude, frame.Motion.YawRate, body.CrawlSpeed, body.CrawlTurnRadius);
            Timeline.LieFaceDown(target, body.CrawlBlendSeconds, dt, frame.State.Dragged);
            if (frame.Prepared.TryPrepare(frame, FloorTimeline.DownedCrawlActionName, out PreparedAction crawl))
            {
                Timeline.Crawl(distance, turnDegrees, body.CrawlSpeed, body.CrawlTurnRadius, crawl.Source.Length);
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
