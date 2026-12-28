using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Downed (Phase 4, decisions 24, 25, 29, 31–33, 37), as <c>Ragdoll.Downed</c> presents it, from poses captured from the
    /// twin. A standing body that goes Downed (in the game it falls as a ragdoll first) blends over 0.5 s from the pose it shows
    /// into the lying pose, on the belly whichever way the body landed, the root moved and turned so the pose lands where the
    /// body is, as <c>RagdollPoseBlend</c> does (<see cref="TakeRootShift"/>); the poser eases
    /// every such blend and carries the body's motion into it. Lying, it crawls: the captured crawl loop, its clock by the
    /// distance covered (and by turning, no faster than <see cref="ProceduralBodySettings.CrawlMaxPlayRate"/>), mixed with the
    /// still pose by speed. Standing up is posed live from however the body lies
    /// (<see cref="GetUpPoser"/>), on the game's clock: control comes back at the game's time, the body still straightening into its stance. Lying and crawling, the body follows the floor (probes under the hips and chest). With a one-handed
    /// gun and an aim, the gun arm reaches toward the aim from the lying pose and the head looks. A ragdoll (Collapsed or Dead,
    /// decisions 29 and 38) holds the bones: the body shows them as the ragdoll left them that frame, and recovering gets up from that
    /// pose, or blends into lying when the body is still Downed, as <c>Ragdoll.BonesReset</c> does.
    /// This layer follows the presentation through those states (<see cref="Timeline"/>), starting each one and moving the
    /// root for it; <see cref="Poser"/> and <see cref="ProneAim"/> draw them.
    /// </summary>
    internal sealed class FloorLayer
    {
        private Vector3 _floorLastRoot;
        private float _floorLastYaw;
        private Vector3 _pendingRootShift;
        private float _pendingRootTurn;
        private bool _hasPendingRootShift;

        /// <summary>The floor's phase and clocks.</summary>
        public FloorTimeline Timeline { get; } = new();

        public FloorPoser Poser { get; } = new();

        public ProneAimLayer ProneAim { get; } = new();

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

        /// <summary>The moving grid under the body took it along: that is no crawling.</summary>
        public void Carry(in GridShift shift)
        {
            _floorLastRoot = shift.Point(_floorLastRoot);
            _floorLastYaw += shift.Degrees;
        }

        /// <summary>Stands the body straight up with no get-up (a restart).</summary>
        public void Reset()
        {
            Timeline.Reset();
            ProneAim.Drop();
            Poser.Turn.Reset();
            _pendingRootShift = Vector3.zero;
            _pendingRootTurn = 0f;
            _hasPendingRootShift = false;
        }

        /// <summary>
        /// Follows the presentation and runs the floor clocks (before the pose is built). True on the frame a get-up starts:
        /// the stance it ends in stands at the root from then on.
        /// </summary>
        public bool Update(ProceduralFrame frame, float dt)
        {
            frame.Bones.Ensure(frame.Rig);
            Poser.EnsureArrays(frame);
            Poser.Observe(frame, dt);
            Transform root = frame.Root;
            ProceduralFloorPhase phaseBefore = Timeline.Phase;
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

            bool startsGettingUp = false;
            switch (Timeline.Phase)
            {
                case ProceduralFloorPhase.BlendingDown:
                    Timeline.TickBlend(dt);
                    break;
                case ProceduralFloorPhase.Lying:
                    TickLying(frame, dt, step.magnitude, turn);
                    break;
                case ProceduralFloorPhase.GettingUp:
                    startsGettingUp = phaseBefore != ProceduralFloorPhase.GettingUp;
                    Timeline.TickGetUp(dt);
                    break;
                case ProceduralFloorPhase.Ragdolled:
                    Poser.CaptureRagdoll(frame);
                    break;
            }

            Timeline.UpdateFollow();
            return startsGettingUp;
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
                    // into lying while still Downed, else getting up. The joints' stretch eases out over it too.
                    frame.Bones.Record(frame.Rig);
                    Poser.HoldPositions(frame);
                    if (down)
                    {
                        BeginLyingDown(frame);
                    }
                    else
                    {
                        BeginGetUp(frame);
                    }

                    Timeline.MarkFromRagdoll();
                    break;
                case ProceduralFloorPhase.None:
                    if (down)
                    {
                        LieDownFromStanding(frame);
                    }

                    break;
                case ProceduralFloorPhase.BlendingDown:
                case ProceduralFloorPhase.Lying:
                    if (!down)
                    {
                        BeginGetUp(frame);
                    }

                    break;
                case ProceduralFloorPhase.GettingUp:
                    if (down)
                    {
                        // Mid get-up: back down from the current pose.
                        BeginLyingDown(frame);
                    }

                    break;
            }
        }

        /// <summary>
        /// A ragdoll takes the body (decision 29): the floor pose stops (a blend, lying, a get-up) and the body shows the
        /// bones as the ragdoll leaves them each frame. The gait and the layers under it keep running unseen; the get-up stands
        /// them at the root again.
        /// </summary>
        private void GoRagdolled()
        {
            Timeline.GoRagdolled();
            Poser.ResetTilt();
            Poser.Turn.Reset();
        }

        /// <summary>
        /// A standing body goes Downed: the bones blend from the pose it shows into lying, as <c>Ragdoll.EnterDowned</c> does for
        /// a standing body the server's ragdoll fall skipped. With no pose shown yet it snaps to lying.
        /// </summary>
        private void LieDownFromStanding(ProceduralFrame frame)
        {
            if (!frame.Bones.HasFinalPose)
            {
                Timeline.LieDown();
                return;
            }

            BeginLyingDown(frame);
        }

        /// <summary>
        /// Holds the pose the body shows and blends it over 0.5 s into lying on the belly (a body that lands face up rolls over
        /// in the blend), as <c>Ragdoll.BonesReset</c> does. The root moves and turns so the pose lands where the body is.
        /// </summary>
        private void BeginLyingDown(ProceduralFrame frame)
        {
            // The blend starts from the pose as shown, the hips' trail and the spine's bend in it.
            Poser.Turn.Reset();
            Transform root = frame.Root;
            // The pose the body shows now, held: its hips as the floor pose placed them before tilting them onto the floor.
            bool wasFollowing = Timeline.Phase == ProceduralFloorPhase.Lying;
            Vector3 hipsWorld = wasFollowing ? root.TransformPoint(Poser.ShownHips) : frame.Bones.FinalHipsWorldPosition;
            Quaternion hipsWorldRotation = wasFollowing ? root.rotation * Poser.ShownHipsRotation : frame.Bones.FinalHipsWorldRotation;
            // Into lying from standing, a ragdoll or a get-up the body is not crawling (the controller is off): the still pose.
            if (!Poser.TrySampleLyingTarget(frame, out Vector3 targetHips, out Quaternion targetHipsRotation))
            {
                Timeline.LieDown();
                return;
            }

            Poser.HoldPose(frame);
            FloorTimeline.AlignRootToFrame(root.position, root.rotation, hipsWorld, hipsWorldRotation * Vector3.up, targetHips, targetHipsRotation,
                true, out Vector3 rootPosition, out Quaternion rootRotation);
            MoveRoot(frame, rootPosition, rootRotation);
            Poser.BlendFrom(Quaternion.Inverse(root.rotation) * (hipsWorld - root.position), Quaternion.Inverse(root.rotation) * hipsWorldRotation);
            Poser.BlendTo(targetHips, targetHipsRotation);
            Timeline.StartBlendDown();
        }

        /// <summary>
        /// Gets up from the pose the body shows. The root goes to where it will stand, facing along the body, and the bones stay
        /// where they are (in the game <c>Ragdoll.BonesReset</c> has done that by now).
        /// </summary>
        private void BeginGetUp(ProceduralFrame frame)
        {
            BodyBones bones = frame.Bones;
            Transform root = frame.Root;
            Poser.Turn.Reset();
            Vector3 hips = bones.FinalHipsWorldPosition;
            Quaternion hipsRotation = bones.FinalHipsWorldRotation;
            bool facingDown = (hipsRotation * Vector3.forward).y < 0f;
            Vector3 ahead = hipsRotation * Vector3.up * (facingDown ? 1f : -1f);
            ahead.y = 0f;
            Quaternion facing = ahead.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(ahead) : root.rotation;
            MoveRoot(frame, GetUpPlan.StandingSpot(hips, facing * Vector3.forward, root.position.y, facingDown), facing);
            bones.Show(frame.Rig, hips, hipsRotation);
            Poser.BeginGetUp(frame, facingDown);
            Timeline.StartGetUp(GetUpAnimation.For(facingDown));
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
