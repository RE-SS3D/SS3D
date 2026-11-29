using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Where a body is between standing and lying (Phase 4's Downed), as the game's <c>Ragdoll</c> moves it.</summary>
    public enum ProceduralFloorPhase
    {
        /// <summary>On its feet: no floor pose.</summary>
        None,
        /// <summary>Playing the fall for its gait; the fall's travel moves the root.</summary>
        Falling,
        /// <summary>The 0.5 s bone blend from the fall's (or a get-up's) last pose into the lying pose.</summary>
        BlendingDown,
        /// <summary>Lying face down (still or crawling) or face up.</summary>
        Lying,
        /// <summary>A face-up body rolling onto its belly to crawl (the same 0.5 s bone blend).</summary>
        Rolling,
        /// <summary>The 0.5 s bone blend from the lying pose into the get-up's first frame.</summary>
        BlendingUp,
        /// <summary>Playing the get-up; control comes back at 80% and the stance takes over over the rest.</summary>
        GettingUp,
        /// <summary>A ragdoll holds the body (Collapsed or Dead): the body shows its bones as the ragdoll left them and writes none.</summary>
        Ragdolled,
    }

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
    /// </summary>
    public sealed partial class ProceduralHumanoidAnimator
    {
        /// <summary>The belly-down lying pose's loop (the controller's Crawl tree at Speed 0: Mix_DownedStill).</summary>
        public const string DownedStillActionName = "Downed Still";

        /// <summary>The crawl loop (the controller's Crawl tree at full crawl speed: Zombie Crawl).</summary>
        public const string DownedCrawlActionName = "Downed Crawl";

        /// <summary>The face-up lying loop (the controller's "Downed Face Up" state).</summary>
        public const string DownedFaceUpActionName = DownedAnimation.FaceUpState;

        private ProceduralFloorPhase _floorPhase;
        private bool _floorSawPresentation;
        private ProceduralPresentation _floorPresentation;
        private bool _floorFaceUp;
        private float _floorClock;
        private float _floorBlend;
        private float _floorSnapshotWeight;
        private float _floorWeight;
        private bool _floorControlBack;
        private bool _floorStartedThisFrame;
        private bool _floorFading;
        private PreparedAction _floorOneShot;
        private Quaternion[] _floorPose;
        private Quaternion[] _floorFrom;
        private Quaternion[] _floorTo;
        private Quaternion[] _floorMix;
        private Vector3 _floorFromHips;
        private Quaternion _floorFromHipsRotation = Quaternion.identity;
        private Vector3 _floorToHips;
        private Quaternion _floorToHipsRotation = Quaternion.identity;
        /// <summary>The floor pose's hips this frame in root space, before the floor tilt (a blend from a lying pose starts untilted).</summary>
        private Vector3 _floorShownHips;
        private Quaternion _floorShownHipsRotation = Quaternion.identity;
        private float _stillTime;
        private float _crawlTime;
        private float _faceUpTime;
        private float _crawlWeight;
        private float _floorTargetCrawl;
        private Vector3 _floorLastRoot;
        private float _floorLastYaw;
        private float _floorFollow;
        private Quaternion _floorTilt = Quaternion.identity;
        private float _floorRise;
        private float _proneAim;
        private float _proneAimError = -1f;
        private Vector3 _pendingRootTravel;
        private Vector3 _pendingRootShift;
        private float _pendingRootTurn;
        private bool _hasPendingRootShift;
        private Quaternion[] _ragdollPose;
        /// <summary>The bones' local positions as the ragdoll left them: its joints stretch a little (1-2 cm measured).</summary>
        private Vector3[] _ragdollPositions;
        private Vector3[] _floorFromPositions;
        /// <summary>The running blend starts from a ragdoll: the bones' stretched positions ease back to rest over it, as the game's bone blend does.</summary>
        private bool _floorFromRagdoll;
        private Vector3 _ragdollHips;
        private Quaternion _ragdollHipsRotation = Quaternion.identity;

        /// <summary>Where the body is between standing and lying.</summary>
        public ProceduralFloorPhase FloorPhase => _floorPhase;

        /// <summary>How much of the body the floor pose holds (1 from the fall until the get-up hands back).</summary>
        public float FloorWeight => _floorWeight;

        /// <summary>Lying (or last lay) face up.</summary>
        public bool FloorFaceUp => _floorFaceUp;

        /// <summary>The playing fall or get-up and its clock, seconds (null outside them).</summary>
        public string FloorOneShotName => _floorOneShot?.Source.Name;

        public float FloorClock => _floorClock;

        /// <summary>How far the prone aim has come in (0 to 1), and how far off the aim the muzzle points, degrees (-1: not aiming).</summary>
        public float ProneAim => _proneAim;

        public float ProneAimError => _proneAimError;

        /// <summary>A one-handed gun with an aim: lying, the body aims from the floor instead of crawling.</summary>
        private bool WantsProneAim => _combat.Mode == HumanoidCombatMode.Ranged && _combat.PistolHold && _combat.HasAimPoint;

        /// <summary>How much of the crawl the lying pose shows (0 still, 1 crawling at full speed).</summary>
        public float CrawlWeight => _crawlWeight;

        /// <summary>
        /// The game would let the body move now (its controller is on): standing, lying or crawling, and from a get-up's control
        /// return; not while it falls, blends, rolls or gets up. For the viewer's driver.
        /// </summary>
        public bool BodyCanMove => _floorPhase == ProceduralFloorPhase.None || _floorPhase == ProceduralFloorPhase.Lying
            || (_floorPhase == ProceduralFloorPhase.GettingUp && _floorControlBack);

        /// <summary>The root travel the body asks for since the last call (a fall's), world space: whatever moves the root applies it.</summary>
        public Vector3 TakeRootTravel()
        {
            Vector3 travel = _pendingRootTravel;
            _pendingRootTravel = Vector3.zero;
            return travel;
        }

        /// <summary>
        /// The body moved its root itself since the last call, lining a lying or get-up pose up with where the body lies, as the
        /// game's bone blend does: by <paramref name="shift"/> (world) and <paramref name="turn"/> degrees about up.
        /// </summary>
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
        public void ResetFloor()
        {
            _floorPhase = ProceduralFloorPhase.None;
            _floorWeight = 0f;
            _floorOneShot = null;
            _floorFollow = 0f;
            _proneAim = 0f;
            _pendingRootTravel = Vector3.zero;
            _pendingRootShift = Vector3.zero;
            _pendingRootTurn = 0f;
            _hasPendingRootShift = false;
            _floorSawPresentation = false;
        }

        /// <summary>
        /// Where the game's bone blend puts the root before blending a body into a frame (<c>RagdollPoseBlend.Begin</c>): turned
        /// about up (with <paramref name="turnToMatch"/>) so the frame's hips point their up axis (toward the head, lying) where the
        /// body's do, then moved across the floor so the frame's hips land on the body's.
        /// </summary>
        public static void AlignRootToFrame(Vector3 rootPosition, Quaternion rootRotation, Vector3 currentHips, Vector3 currentHipsUp,
            Vector3 frameHipsRoot, Quaternion frameHipsRotationRoot, bool turnToMatch, out Vector3 newRootPosition, out Quaternion newRootRotation)
        {
            Vector3 frameHips = rootPosition + (rootRotation * frameHipsRoot);
            newRootRotation = rootRotation;
            if (turnToMatch)
            {
                Vector3 from = Vector3.ProjectOnPlane(rootRotation * (frameHipsRotationRoot * Vector3.up), Vector3.up);
                Vector3 to = Vector3.ProjectOnPlane(currentHipsUp, Vector3.up);
                if (from.sqrMagnitude >= 0.01f && to.sqrMagnitude >= 0.01f)
                {
                    Quaternion turn = Quaternion.AngleAxis(Vector3.SignedAngle(from, to, Vector3.up), Vector3.up);
                    newRootRotation = turn * rootRotation;
                    frameHips = rootPosition + (turn * (frameHips - rootPosition));
                }
            }

            Vector3 offset = currentHips - frameHips;
            offset.y = 0f;
            newRootPosition = rootPosition + offset;
        }

        /// <summary>
        /// The crawl loop's clock (seconds into the loop captured at full crawl speed) after moving <paramref name="distance"/>
        /// and turning <paramref name="turnDegrees"/>: a full-speed second per <paramref name="crawlSpeed"/> metres, and turning
        /// counts as crawling the arc at <paramref name="turnRadius"/>.
        /// </summary>
        public static float AdvanceCrawlClock(float time, float distance, float turnDegrees, float crawlSpeed, float turnRadius, float cycle)
        {
            float travelled = Mathf.Abs(distance) + (Mathf.Abs(turnDegrees) * Mathf.Deg2Rad * turnRadius);
            return Mathf.Repeat(time + (travelled / Mathf.Max(0.01f, crawlSpeed)), Mathf.Max(0.001f, cycle));
        }

        /// <summary>How much of the crawl a lying body shows at <paramref name="speed"/> m/s turning <paramref name="yawRate"/> °/s.</summary>
        public static float CrawlWeightFor(float speed, float yawRate, float crawlSpeed, float turnRadius)
        {
            return Mathf.Clamp01((speed + (Mathf.Abs(yawRate) * Mathf.Deg2Rad * turnRadius)) / Mathf.Max(0.01f, crawlSpeed));
        }

        /// <summary>Follows the presentation, runs the floor clocks and hands out the fall's travel (before the pose is built).</summary>
        private void UpdateFloor(float dt)
        {
            EnsureBones();
            EnsureFloorArrays();
            ProceduralPresentation presentation = _bodyState.Presentation;
            if (!_floorSawPresentation)
            {
                _floorSawPresentation = true;
                _floorPresentation = presentation;
                _floorLastRoot = transform.position;
                _floorLastYaw = transform.eulerAngles.y;
                // A body that starts Downed (a late joiner) snaps to lying, as the game's does; one that starts ragdolled lies as the ragdoll does.
                if (IsRagdolled(presentation))
                {
                    GoRagdolled();
                }
                else if (presentation == ProceduralPresentation.Downed && _floorPhase == ProceduralFloorPhase.None)
                {
                    LieDown(false, true);
                }
            }
            else if (presentation != _floorPresentation)
            {
                _floorPresentation = presentation;
                OnPresentationChanged(presentation);
            }

            Vector3 step = transform.position - _floorLastRoot;
            step.y = 0f;
            float turn = Mathf.DeltaAngle(_floorLastYaw, transform.eulerAngles.y);
            _floorLastRoot = transform.position;
            _floorLastYaw = transform.eulerAngles.y;

            bool started = _floorStartedThisFrame;
            _floorStartedThisFrame = false;
            switch (_floorPhase)
            {
                case ProceduralFloorPhase.Falling:
                    if (!started)
                    {
                        TickFall(dt);
                    }

                    break;
                case ProceduralFloorPhase.BlendingDown:
                case ProceduralFloorPhase.Rolling:
                case ProceduralFloorPhase.BlendingUp:
                    TickFloorBlend(dt);
                    break;
                case ProceduralFloorPhase.Lying:
                    TickLying(dt, step.magnitude, turn);
                    break;
                case ProceduralFloorPhase.GettingUp:
                    TickGetUp(dt);
                    break;
                case ProceduralFloorPhase.Ragdolled:
                    CaptureRagdollPose();
                    break;
            }

            // Into lying the tilt comes in with the blend, out of it it goes with the blend (the held pose starts untilted). A ragdoll
            // already lies on the floor as it is, so a get-up from one has no tilt to take off.
            bool following = _floorPhase == ProceduralFloorPhase.Lying || _floorPhase == ProceduralFloorPhase.Rolling;
            _floorFollow = following ? 1f
                : _floorPhase == ProceduralFloorPhase.BlendingDown ? _floorBlend
                : _floorPhase == ProceduralFloorPhase.BlendingUp && !_floorFromRagdoll ? 1f - _floorBlend
                : 0f;
        }

        private static bool IsRagdolled(ProceduralPresentation presentation) =>
            presentation == ProceduralPresentation.Collapsed || presentation == ProceduralPresentation.Dead;

        private void OnPresentationChanged(ProceduralPresentation presentation)
        {
            if (IsRagdolled(presentation))
            {
                if (_floorPhase != ProceduralFloorPhase.Ragdolled)
                {
                    GoRagdolled();
                }

                return;
            }

            bool down = presentation == ProceduralPresentation.Downed;
            switch (_floorPhase)
            {
                case ProceduralFloorPhase.Ragdolled:
                    // Recovering blends from the ragdoll's pose as the bones hold it now (the game's bone blend captures the same):
                    // into lying for the hips' facing while still Downed, else into the get-up for it. The joints' stretch eases out
                    // over the blend too.
                    RecordFinalPose();
                    for (int b = 0; b < _wholeBodyBones.Length; b++)
                    {
                        _floorFromPositions[b] = _wholeBodyBones[b].localPosition;
                    }

                    BeginFloorBlend(down ? ProceduralFloorPhase.BlendingDown : ProceduralFloorPhase.BlendingUp, down);
                    _floorFromRagdoll = _floorPhase == ProceduralFloorPhase.BlendingDown || _floorPhase == ProceduralFloorPhase.BlendingUp;
                    break;
                case ProceduralFloorPhase.None:
                    if (down)
                    {
                        StartFall();
                    }

                    break;
                case ProceduralFloorPhase.Falling:
                case ProceduralFloorPhase.BlendingDown:
                case ProceduralFloorPhase.Lying:
                case ProceduralFloorPhase.Rolling:
                    if (!down)
                    {
                        // Leaving Downed stands up from wherever the body is, with the get-up for its facing.
                        BeginFloorBlend(ProceduralFloorPhase.BlendingUp, false);
                    }

                    break;
                case ProceduralFloorPhase.BlendingUp:
                case ProceduralFloorPhase.GettingUp:
                    if (down)
                    {
                        // Mid get-up: back down from the current pose.
                        BeginFloorBlend(ProceduralFloorPhase.BlendingDown, true);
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
            _floorPhase = ProceduralFloorPhase.Ragdolled;
            _floorFromRagdoll = false;
            _floorWeight = 1f;
            _floorOneShot = null;
            _floorControlBack = false;
            _floorFading = false;
            _floorFollow = 0f;
            _floorTilt = Quaternion.identity;
            _floorRise = 0f;
            _pendingRootTravel = Vector3.zero;
        }

        /// <summary>The bones as the ragdoll left them this frame, before anything of the body's writes them.</summary>
        private void CaptureRagdollPose()
        {
            if (_ragdollPose == null || _ragdollPose.Length != _wholeBodyBones.Length)
            {
                _ragdollPose = new Quaternion[_wholeBodyBones.Length];
                _ragdollPositions = new Vector3[_wholeBodyBones.Length];
            }

            for (int b = 0; b < _wholeBodyBones.Length; b++)
            {
                _ragdollPose[b] = _wholeBodyBones[b].localRotation;
                _ragdollPositions[b] = _wholeBodyBones[b].localPosition;
            }

            _ragdollHips = _rig.Hips.position;
            _ragdollHipsRotation = _rig.Hips.rotation;
        }

        /// <summary>Puts the ragdoll's pose back over whatever the body's layers wrote this frame.</summary>
        private void WriteRagdollPose()
        {
            if (_ragdollPose == null)
            {
                return;
            }

            for (int b = 0; b < _wholeBodyBones.Length; b++)
            {
                _wholeBodyBones[b].SetLocalPositionAndRotation(_ragdollPositions[b], _ragdollPose[b]);
            }

            _rig.Hips.SetPositionAndRotation(_ragdollHips, _ragdollHipsRotation);
        }

        /// <summary>The fall for the gait, cross-fading in from the pose the body last showed, as the controller's fall states do.</summary>
        private void StartFall()
        {
            DownedAnimation.Clip clip = DownedAnimation.FallFor(_bodyState.GaitSpeed);
            if (!TryPrepareFloor(clip.StateName, out PreparedAction fall))
            {
                // Nothing captured: straight to lying.
                LieDown(false, true);
                return;
            }

            System.Array.Copy(_finalPose, _floorFrom, _finalPose.Length);
            _floorFromHips = _finalHipsPosition;
            _floorFromHipsRotation = _finalHipsRotation;
            _floorOneShot = fall;
            _floorPhase = ProceduralFloorPhase.Falling;
            _floorWeight = 1f;
            _floorClock = 0f;
            _floorSnapshotWeight = _hasFinalPose ? 1f : 0f;
            _floorControlBack = false;
            _floorFading = false;
            // The controller's cross-fade does not advance the fall on the frame it starts (measured on the twin).
            _floorStartedThisFrame = true;
        }

        private void TickFall(float dt)
        {
            HumanoidAction source = _floorOneShot.Source;
            if (_floorClock >= source.Length)
            {
                // The game sees the fall's end a frame after the Animator reached it, then blends the held last pose into lying.
                BeginFloorBlend(ProceduralFloorPhase.BlendingDown, true);
                return;
            }

            float before = _floorClock;
            _floorClock = Mathf.Min(_floorClock + dt, source.Length);
            _floorSnapshotWeight = Mathf.MoveTowards(_floorSnapshotWeight, 0f, dt / Mathf.Max(0.001f, source.BlendInSeconds));
            if (source.HasRootPath && !_overAnimator)
            {
                // The whole of the fall's root motion from its first frame: the controller's cross-fade out of Empty Override (which
                // has none) does not scale it down (measured on the twin).
                Vector3 local = source.RootTravelAt(_floorClock) - source.RootTravelAt(before);
                Vector3 world = transform.rotation * local;
                world.y = 0f;
                _pendingRootTravel += world;
            }
        }

        /// <summary>
        /// Holds the pose the body shows and blends it over 0.5 s into a target's first frame, as <c>Ragdoll.BonesReset</c> does: into
        /// lying (by the hips' facing; a face-up body that crawls rolls onto its belly) or into the get-up for the hips' facing. The root
        /// moves (and, into lying, turns) so the frame lands where the body is.
        /// </summary>
        private void BeginFloorBlend(ProceduralFloorPhase phase, bool intoDowned)
        {
            _floorFromRagdoll = false;
            // The pose the body shows now, held: its hips as the floor pose placed them before tilting them onto the floor.
            bool wasFollowing = _floorPhase == ProceduralFloorPhase.Lying || _floorPhase == ProceduralFloorPhase.Rolling;
            Vector3 hipsWorld = wasFollowing ? transform.TransformPoint(_floorShownHips) : _finalHipsWorldPosition;
            Quaternion hipsWorldRotation = wasFollowing ? transform.rotation * _floorShownHipsRotation : _finalHipsWorldRotation;
            bool facingDown = (hipsWorldRotation * Vector3.forward).y < 0f;
            bool rolling = phase == ProceduralFloorPhase.Rolling;
            Quaternion[] target = _floorTo;
            Vector3 targetHips;
            Quaternion targetHipsRotation;
            if (intoDowned || rolling)
            {
                bool faceUp = !rolling && !facingDown;
                // Into lying from a fall or a get-up the body is not crawling (the controller is off; what moves it is the fall's
                // travel): the still pose. A roll goes to the crawl as the body is moving.
                float crawl = rolling ? CrawlWeightFor(_velocity.magnitude, _yawRate, _body.CrawlSpeed, _body.CrawlTurnRadius) : 0f;
                _floorTargetCrawl = crawl;
                if (!SampleLyingFirstFrame(faceUp, crawl, target, out targetHips, out targetHipsRotation))
                {
                    LieDown(faceUp, true);
                    return;
                }

                _floorFaceUp = faceUp;
                _floorOneShot = null;
            }
            else
            {
                GetUpAnimation.Clip clip = GetUpAnimation.For(facingDown);
                if (!TryPrepareFloor(clip.StateName, out PreparedAction getUp))
                {
                    StandStraightUp();
                    return;
                }

                _floorOneShot = getUp;
                SampleWhole(getUp, 0f, target, out targetHips, out targetHipsRotation);
            }

            System.Array.Copy(_finalPose, _floorFrom, _finalPose.Length);
            AlignRootToFrame(transform.position, transform.rotation, hipsWorld, hipsWorldRotation * Vector3.up, targetHips, targetHipsRotation,
                intoDowned || rolling, out Vector3 rootPosition, out Quaternion rootRotation);
            MoveRootForFloor(rootPosition, rootRotation);
            _floorFromHips = Quaternion.Inverse(transform.rotation) * (hipsWorld - transform.position);
            _floorFromHipsRotation = Quaternion.Inverse(transform.rotation) * hipsWorldRotation;
            _floorToHips = targetHips;
            _floorToHipsRotation = targetHipsRotation;
            _floorPhase = phase;
            _floorWeight = 1f;
            _floorBlend = 0f;
            _floorControlBack = false;
            _floorFading = false;
        }

        private void TickFloorBlend(float dt)
        {
            _floorBlend = Mathf.Min(1f, _floorBlend + (dt / GetUpAnimation.BlendInSeconds));
            if (_floorBlend < 1f)
            {
                return;
            }

            _floorFromRagdoll = false;

            if (_floorPhase == ProceduralFloorPhase.BlendingUp)
            {
                // The get-up starts on the frame the blend ends, at its first frame (the Animator's Play does not advance it then).
                _floorPhase = ProceduralFloorPhase.GettingUp;
                _floorClock = 0f;
                _floorFading = false;
                return;
            }

            LieDown(_floorFaceUp, false);
        }

        /// <summary>Into the lying loop for the facing; <paramref name="snap"/> starts it fresh (no blend before it).</summary>
        private void LieDown(bool faceUp, bool snap)
        {
            _floorPhase = ProceduralFloorPhase.Lying;
            _floorFaceUp = faceUp;
            _floorWeight = 1f;
            _floorOneShot = null;
            _floorControlBack = false;
            _floorFading = false;
            _stillTime = 0f;
            _crawlTime = 0f;
            _faceUpTime = 0f;
            // The lying state starts from the frame the blend went to: still, or (after a roll) crawling as the body moved.
            _crawlWeight = snap ? 0f : _floorTargetCrawl;
        }

        private void TickLying(float dt, float distance, float turnDegrees)
        {
            if (_floorFaceUp)
            {
                // Face up, the body lies still until it moves; then it rolls onto its belly (the controller waits for the roll).
                // Turning alone does not (the game's WantsToCrawl asks for movement).
                if (distance > 0.0005f)
                {
                    BeginFloorBlend(ProceduralFloorPhase.Rolling, false);
                    return;
                }

                _faceUpTime += dt;
                return;
            }

            // A prone aim holds the lying pose still (decision 37), turning or not.
            float target = WantsProneAim ? 0f : CrawlWeightFor(_velocity.magnitude, _yawRate, _body.CrawlSpeed, _body.CrawlTurnRadius);
            _crawlWeight = Mathf.MoveTowards(_crawlWeight, target, dt / Mathf.Max(0.001f, _body.CrawlBlendSeconds));
            _stillTime += dt;
            if (TryPrepareFloor(DownedCrawlActionName, out PreparedAction crawl))
            {
                _crawlTime = AdvanceCrawlClock(_crawlTime, distance, turnDegrees, _body.CrawlSpeed, _body.CrawlTurnRadius, crawl.Source.Length);
            }
        }

        private void TickGetUp(float dt)
        {
            HumanoidAction source = _floorOneShot.Source;
            _floorClock = Mathf.Min(_floorClock + dt, source.Length);
            if (_floorFading && !_floorControlBack)
            {
                // The game sees the get-up pass 80% a frame after the Animator does, and hands control back then.
                _floorControlBack = true;
            }

            if (!_floorFading && _floorClock >= source.BlendOutStart)
            {
                // The controller's exit transition starts: the feet go to the gait where the get-up leaves them, and the stance
                // takes over across the rest.
                _floorFading = true;
                HandBackToGait();
            }

            if (_floorFading)
            {
                _floorWeight = Mathf.MoveTowards(_floorWeight, 0f, dt / Mathf.Max(0.001f, source.BlendOutSeconds));
                if (_floorWeight <= 0f || _floorClock >= source.Length)
                {
                    StandStraightUp();
                }
            }
        }

        private void StandStraightUp()
        {
            _floorPhase = ProceduralFloorPhase.None;
            _floorWeight = 0f;
            _floorOneShot = null;
            _floorFollow = 0f;
        }

        /// <summary>Plants the gait's feet where the floor pose shows them now and settles the springs there.</summary>
        private void HandBackToGait()
        {
            Vector3 left = _rig.LegLeft.End.position;
            Vector3 right = _rig.LegRight.End.position;
            float leftYaw = FootYaw(_rig.LegLeft.End, _rig.ToesLeft);
            float rightYaw = FootYaw(_rig.LegRight.End, _rig.ToesRight);
            _gaitGenerator.PlantAt(left, leftYaw, right, rightYaw, transform.position.y, _probe);
            _smoothedFloorY = transform.position.y;
            ResetSecondaryMotion();
        }

        private static float FootYaw(Transform foot, Transform toes)
        {
            Vector3 along = toes.position - foot.position;
            along.y = 0f;
            return along.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(along).eulerAngles.y : foot.eulerAngles.y;
        }

        /// <summary>Moves the root to line a frame up (a teleport the gait must not read as speed) and records it for the root's mover.</summary>
        private void MoveRootForFloor(Vector3 position, Quaternion rotation)
        {
            if (_overAnimator)
            {
                // In the game Ragdoll moves the root for its own bone blend (RagdollPoseBlend.Begin) the same frame: the
                // blend starts from the root it left.
                return;
            }

            Vector3 shift = position - transform.position;
            float turn = Mathf.DeltaAngle(transform.eulerAngles.y, rotation.eulerAngles.y);
            if (shift.sqrMagnitude < 1e-10f && Mathf.Abs(turn) < 1e-4f)
            {
                return;
            }

            transform.SetPositionAndRotation(position, rotation);
            _pendingRootShift += shift;
            _pendingRootTurn += turn;
            _hasPendingRootShift = true;
            _lastRootPosition = position;
            _lastRootYaw = rotation.eulerAngles.y;
            _floorLastRoot = position;
            _floorLastYaw = rotation.eulerAngles.y;
        }

        private bool TryPrepareFloor(string actionName, out PreparedAction prepared)
        {
            prepared = null;
            if (_actionLibrary == null || !_actionLibrary.TryGet(actionName, out HumanoidAction source) || source.Keys.Count == 0)
            {
                return false;
            }

            EnsureBones();
            prepared = Prepare(source, false);
            return true;
        }

        /// <summary>An action's whole-body pose at <paramref name="time"/> into <paramref name="pose"/> (bones it lacks keep theirs).</summary>
        private void SampleWhole(PreparedAction action, float time, Quaternion[] pose, out Vector3 hips, out Quaternion hipsRotation)
        {
            action.Curve.Evaluate(time, action.Scratch, out hips, out hipsRotation);
            hips *= _rig.BodyScale;
            int[] channels = action.WholeChannels;
            for (int b = 0; b < _wholeBodyBones.Length; b++)
            {
                pose[b] = channels[b] >= 0 ? action.Scratch[channels[b]] : _wholeBodyBones[b].localRotation;
            }
        }

        /// <summary>The lying state's first frame: face up, or the belly-down mix of the still pose and the crawl by <paramref name="crawl"/>.</summary>
        private bool SampleLyingFirstFrame(bool faceUp, float crawl, Quaternion[] pose, out Vector3 hips, out Quaternion hipsRotation)
        {
            hips = Vector3.zero;
            hipsRotation = Quaternion.identity;
            if (faceUp)
            {
                if (!TryPrepareFloor(DownedFaceUpActionName, out PreparedAction lying))
                {
                    return false;
                }

                SampleWhole(lying, 0f, pose, out hips, out hipsRotation);
                return true;
            }

            if (!TryPrepareFloor(DownedStillActionName, out PreparedAction still))
            {
                return false;
            }

            SampleWhole(still, 0f, pose, out hips, out hipsRotation);
            if (crawl > 0.001f && TryPrepareFloor(DownedCrawlActionName, out PreparedAction crawling))
            {
                SampleWhole(crawling, 0f, _floorMix, out Vector3 crawlHips, out Quaternion crawlHipsRotation);
                MixInto(pose, _floorMix, crawl, ref hips, ref hipsRotation, crawlHips, crawlHipsRotation);
            }

            return true;
        }

        private static void MixInto(Quaternion[] pose, Quaternion[] other, float t, ref Vector3 hips, ref Quaternion hipsRotation, Vector3 otherHips,
            Quaternion otherHipsRotation)
        {
            for (int b = 0; b < pose.Length; b++)
            {
                pose[b] = Quaternion.Slerp(pose[b], other[b], t);
            }

            hips = Vector3.Lerp(hips, otherHips, t);
            hipsRotation = Quaternion.Slerp(hipsRotation, otherHipsRotation, t);
        }

        /// <summary>
        /// Writes the floor pose over everything the body did this frame, by <see cref="FloorWeight"/>: the bones by their local
        /// rotations, the hips by their root-space pose, then (lying) tilted and lifted onto the floor. Then the prone aim.
        /// </summary>
        private void ApplyFloorPose(float dt)
        {
            if (_floorPhase == ProceduralFloorPhase.Ragdolled)
            {
                WriteRagdollPose();
                _proneAim = 0f;
                _proneAimError = -1f;
                return;
            }

            if (_floorPhase == ProceduralFloorPhase.None || _floorWeight <= 0f)
            {
                _proneAim = 0f;
                return;
            }

            Vector3 hips;
            Quaternion hipsRotation;
            switch (_floorPhase)
            {
                case ProceduralFloorPhase.Falling:
                    SampleWhole(_floorOneShot, _floorClock, _floorPose, out hips, out hipsRotation);
                    if (_floorSnapshotWeight > 0f)
                    {
                        MixInto(_floorPose, _floorFrom, _floorSnapshotWeight, ref hips, ref hipsRotation, _floorFromHips, _floorFromHipsRotation);
                    }

                    break;
                case ProceduralFloorPhase.BlendingDown:
                case ProceduralFloorPhase.Rolling:
                case ProceduralFloorPhase.BlendingUp:
                    // RagdollPoseBlend lerps every bone's local pose.
                    for (int b = 0; b < _floorPose.Length; b++)
                    {
                        _floorPose[b] = Quaternion.Lerp(_floorFrom[b], _floorTo[b], _floorBlend);
                    }

                    if (_floorFromRagdoll)
                    {
                        // The layers under the floor pose put the bones at their rest positions this frame: ease out of the stretch.
                        for (int b = 0; b < _wholeBodyBones.Length; b++)
                        {
                            Transform bone = _wholeBodyBones[b];
                            bone.localPosition = Vector3.Lerp(_floorFromPositions[b], bone.localPosition, _floorBlend);
                        }
                    }

                    hips = Vector3.Lerp(_floorFromHips, _floorToHips, _floorBlend);
                    hipsRotation = Quaternion.Lerp(_floorFromHipsRotation, _floorToHipsRotation, _floorBlend);
                    break;
                case ProceduralFloorPhase.Lying:
                    SampleLying(out hips, out hipsRotation);
                    break;
                default:
                    SampleWhole(_floorOneShot, _floorClock, _floorPose, out hips, out hipsRotation);
                    break;
            }

            _floorShownHips = hips;
            _floorShownHipsRotation = hipsRotation;
            float weight = _floorWeight;
            for (int b = 0; b < _wholeBodyBones.Length; b++)
            {
                Transform bone = _wholeBodyBones[b];
                bone.localRotation = weight < 1f ? Quaternion.Slerp(bone.localRotation, _floorPose[b], weight) : _floorPose[b];
            }

            Vector3 hipsWorld = transform.position + (transform.rotation * hips);
            Quaternion hipsWorldRotation = transform.rotation * hipsRotation;
            if (weight < 1f)
            {
                hipsWorld = Vector3.Lerp(_rig.Hips.position, hipsWorld, weight);
                hipsWorldRotation = Quaternion.Slerp(_rig.Hips.rotation, hipsWorldRotation, weight);
            }

            _rig.Hips.SetPositionAndRotation(hipsWorld, hipsWorldRotation);
            FollowFloor(dt);
            ApplyProneAim(dt);
        }

        private void SampleLying(out Vector3 hips, out Quaternion hipsRotation)
        {
            if (_floorFaceUp)
            {
                if (TryPrepareFloor(DownedFaceUpActionName, out PreparedAction lying))
                {
                    SampleWhole(lying, Mathf.Repeat(_faceUpTime, lying.Source.Length), _floorPose, out hips, out hipsRotation);
                    return;
                }
            }
            else if (TryPrepareFloor(DownedStillActionName, out PreparedAction still))
            {
                SampleWhole(still, Mathf.Repeat(_stillTime, still.Source.Length), _floorPose, out hips, out hipsRotation);
                if (_crawlWeight > 0.001f && TryPrepareFloor(DownedCrawlActionName, out PreparedAction crawl))
                {
                    SampleWhole(crawl, _crawlTime, _floorMix, out Vector3 crawlHips, out Quaternion crawlHipsRotation);
                    MixInto(_floorPose, _floorMix, _crawlWeight, ref hips, ref hipsRotation, crawlHips, crawlHipsRotation);
                }

                return;
            }

            // Nothing captured: hold whatever the floor pose last was.
            hips = _finalHipsPosition;
            hipsRotation = _finalHipsRotation;
            System.Array.Copy(_finalPose, _floorPose, _floorPose.Length);
        }

        /// <summary>
        /// Lying, the body lies along the floor (decision 32): probes under the feet, the hips and the neck give the floor's slope
        /// along the body (a line through their heights, so a step edge under the body reads as the stairs' slope, not the step's)
        /// and across it (their normals); the body tilts by that about the point under the hips and rises to the line there. The
        /// twin's lying clips ignore the slope.
        /// </summary>
        private void FollowFloor(float dt)
        {
            if (_floorFollow <= 0.001f)
            {
                _floorTilt = Quaternion.identity;
                _floorRise = 0f;
                return;
            }

            Vector3 root = transform.position;
            Vector3 hips = _rig.Hips.position;
            Vector3 neck = _rig.Neck.position;
            Vector3 feet = (_rig.LegLeft.End.position + _rig.LegRight.End.position) * 0.5f;
            Vector3 along = neck - feet;
            along.y = 0f;
            Quaternion tilt = Quaternion.identity;
            float rise = 0f;
            if (along.sqrMagnitude > 0.01f)
            {
                along.Normalize();
                ProbeFloor(feet, root.y, out Vector3 underFeet, out Vector3 feetNormal);
                ProbeFloor(hips, root.y, out Vector3 underHips, out Vector3 hipsNormal);
                ProbeFloor(neck, root.y, out Vector3 underNeck, out Vector3 neckNormal);
                FitFloorLine(underFeet, underHips, underNeck, along, out float slope, out float heightAtHips);
                Vector3 across = Vector3.Cross(Vector3.up, along);
                float pitch = Mathf.Clamp(Mathf.Atan(slope) * Mathf.Rad2Deg, -_body.MaxFloorTilt, _body.MaxFloorTilt);
                Vector3 normal = (feetNormal + hipsNormal + neckNormal).normalized;
                float roll = Mathf.Clamp(Mathf.Atan2(Vector3.Dot(normal, across), normal.y) * Mathf.Rad2Deg, -_body.MaxFloorTilt, _body.MaxFloorTilt);
                // Unity turns +Z toward -Y for a positive angle about +X: raising the head end is negative about the across axis.
                tilt = Quaternion.AngleAxis(-pitch, across) * Quaternion.AngleAxis(-roll, along);
                rise = heightAtHips - root.y;
            }

            float rate = 1f - Mathf.Exp(-_body.FloorFollowRate * dt);
            _floorTilt = Quaternion.Slerp(_floorTilt, tilt, rate);
            _floorRise = Mathf.Lerp(_floorRise, rise, rate);
            Quaternion applied = Quaternion.Slerp(Quaternion.identity, _floorTilt, _floorFollow);
            Vector3 pivot = new(hips.x, root.y, hips.z);
            Vector3 placed = pivot + (applied * (hips - pivot)) + (Vector3.up * (_floorRise * _floorFollow));
            _rig.Hips.SetPositionAndRotation(placed, applied * _rig.Hips.rotation);
        }

        /// <summary>
        /// The straight line (least squares) through three floor points along <paramref name="along"/> (flat, unit): its rise per
        /// metre, and its height at <paramref name="b"/>.
        /// </summary>
        public static void FitFloorLine(Vector3 a, Vector3 b, Vector3 c, Vector3 along, out float slope, out float heightAtB)
        {
            float sa = Vector3.Dot(a, along);
            float sb = Vector3.Dot(b, along);
            float sc = Vector3.Dot(c, along);
            float meanS = (sa + sb + sc) / 3f;
            float meanH = (a.y + b.y + c.y) / 3f;
            float spread = ((sa - meanS) * (sa - meanS)) + ((sb - meanS) * (sb - meanS)) + ((sc - meanS) * (sc - meanS));
            slope = spread > 1e-6f
                ? (((sa - meanS) * (a.y - meanH)) + ((sb - meanS) * (b.y - meanH)) + ((sc - meanS) * (c.y - meanH))) / spread
                : 0f;
            heightAtB = meanH + (slope * (sb - meanS));
        }

        private bool ProbeFloor(Vector3 at, float rootHeight, out Vector3 point, out Vector3 normal)
        {
            Vector3 origin = new(at.x, Mathf.Max(at.y, rootHeight) + _body.FloorProbeHeight, at.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, _body.FloorProbeHeight * 2.5f, _groundMask, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                normal = hit.normal;
                return true;
            }

            point = new Vector3(at.x, rootHeight, at.z);
            normal = Vector3.up;
            return false;
        }

        /// <summary>
        /// Downed with a one-handed gun and an aim (decision 37): the gun arm reaches from the lying pose toward the aim by IK, the
        /// gun turned onto it, kept off the floor, and the head looks. A held item's hand keeps its grip, crawling or not.
        /// </summary>
        private void ApplyProneAim(float dt)
        {
            bool lying = _floorPhase == ProceduralFloorPhase.Lying;
            _proneAim = Mathf.MoveTowards(_proneAim, lying && WantsProneAim ? 1f : 0f, dt * _body.AimBlendRate);
            _proneAimError = -1f;
            bool weaponLeft = _combat.WeaponInLeftHand;
            if (_combat.PrimaryFingers != null && _floorWeight > 0f)
            {
                ShapeFingers(weaponLeft, _combat.PrimaryFingers, _floorWeight);
            }

            if (_proneAim <= 0.001f)
            {
                return;
            }

            TwoBoneChain arm = weaponLeft ? _rig.ArmLeft : _rig.ArmRight;
            Transform display = weaponLeft ? _rig.HoldLeft : _rig.HoldRight;
            Vector3 aimPoint = _combat.AimPoint;
            Vector3 shoulder = arm.Upper.position;
            Vector3 aim = AimDirection(shoulder, aimPoint);
            Vector3 hand = shoulder + (aim * (arm.Length * _body.ProneAimReach));
            float floor = ProbeFloor(hand, transform.position.y, out Vector3 under, out _) ? under.y : transform.position.y;
            hand.y = Mathf.Max(hand.y, floor + _body.ProneAimClearance);
            Vector3 outward = shoulder - _rig.Neck.position;
            outward.y = 0f;
            Vector3 pole = ((-Vector3.up * 0.6f) + (outward.sqrMagnitude > 1e-6f ? outward.normalized : -transform.right)).normalized;
            Vector3 start = arm.End.position;
            for (int i = 0; i < 2; i++)
            {
                Vector3 displayOffset = display != null ? display.position - arm.End.position : Vector3.zero;
                arm.Solve(Vector3.Lerp(start, hand - displayOffset, _proneAim), pole);
                if (_combat.Muzzle == null)
                {
                    break;
                }

                Quaternion turn = Quaternion.FromToRotation(_combat.Muzzle.forward, AimDirection(_combat.Muzzle.position, aimPoint));
                arm.End.rotation = Quaternion.Slerp(Quaternion.identity, turn, _proneAim) * arm.End.rotation;
            }

            if (_combat.Muzzle != null)
            {
                _proneAimError = Vector3.Angle(_combat.Muzzle.forward, AimDirection(_combat.Muzzle.position, aimPoint));
            }

            Vector3 look = _rig.Head.rotation * (Quaternion.Inverse(_measure.HeadRootRotation) * Vector3.forward);
            Vector3 toAim = AimDirection(_rig.Head.position, aimPoint);
            Quaternion lookTurn = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(look, toAim), _body.ProneHeadMaxTurn);
            _rig.Head.rotation = Quaternion.Slerp(Quaternion.identity, lookTurn, _body.ProneHeadLookWeight * _proneAim) * _rig.Head.rotation;
        }

        private void EnsureFloorArrays()
        {
            if (_floorPose != null && _floorPose.Length == _wholeBodyBones.Length)
            {
                return;
            }

            _floorPose = new Quaternion[_wholeBodyBones.Length];
            _floorFrom = new Quaternion[_wholeBodyBones.Length];
            _floorTo = new Quaternion[_wholeBodyBones.Length];
            _floorMix = new Quaternion[_wholeBodyBones.Length];
            _floorFromPositions = new Vector3[_wholeBodyBones.Length];
        }
    }
}
