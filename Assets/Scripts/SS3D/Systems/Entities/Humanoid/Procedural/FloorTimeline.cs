using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Where a body is between standing and lying, and how far through it: the floor's phases, weights and clocks, which
    /// <see cref="FloorLayer"/> moves on and <see cref="FloorPoser"/> draws. It touches no bones and moves nothing.
    /// </summary>
    public sealed class FloorTimeline
    {
        /// <summary>The belly-down lying pose's loop (the controller's Crawl tree at Speed 0: Mix_DownedStill).</summary>
        public const string DownedStillActionName = "Downed Still";

        /// <summary>The crawl loop (the controller's Crawl tree at full crawl speed: Zombie Crawl).</summary>
        public const string DownedCrawlActionName = "Downed Crawl";

        private bool _sawPresentation;
        private ProceduralPresentation _presentation;
        private bool _startedThisFrame;
        private bool _fading;

        internal ProceduralFloorPhase Phase { get; private set; }

        /// <summary>How much of the body the floor pose holds (1 from the fall until the get-up hands back).</summary>
        internal float Weight { get; private set; }

        /// <summary>The playing fall or get-up, or null.</summary>
        internal PreparedAction OneShot { get; private set; }

        /// <summary>The playing fall or get-up's clock, seconds.</summary>
        internal float Clock { get; private set; }

        /// <summary>The running bone blend, 0 to 1, by its clock.</summary>
        internal float Blend { get; private set; }

        /// <summary>The running bone blend as drawn: eased in and out, so the pose sets off and arrives without a jolt.</summary>
        internal float EasedBlend => ProceduralMath.SmoothStep(0f, 1f, Blend);

        /// <summary>How much of the pose the fall started from still shows, by its clock.</summary>
        internal float SnapshotWeight { get; private set; }

        /// <summary>How much of the pose the fall started from still shows, as drawn (eased in and out).</summary>
        internal float EasedSnapshotWeight => ProceduralMath.SmoothStep(0f, 1f, SnapshotWeight);

        /// <summary>The get-up has handed control back.</summary>
        internal bool ControlBack { get; private set; }

        /// <summary>The running blend starts from a ragdoll: the bones' stretched positions ease back to rest over it, as the game's bone blend does.</summary>
        internal bool FromRagdoll { get; private set; }

        internal float StillTime { get; private set; }

        internal float CrawlTime { get; private set; }

        /// <summary>How much of the crawl the lying pose shows (0 the still pose, 1 the crawl): once it crawls, the crawl stays.</summary>
        internal float CrawlWeight { get; private set; }

        /// <summary>How much the lying pose follows the floor's slope, 0 to 1.</summary>
        internal float Follow { get; private set; }

        /// <summary>
        /// The game would let the body move now (its controller is on): standing, lying or crawling, and from a get-up's control
        /// return; not while it falls, blends or gets up.
        /// </summary>
        internal bool BodyCanMove => Phase == ProceduralFloorPhase.None || Phase == ProceduralFloorPhase.Lying
            || (Phase == ProceduralFloorPhase.GettingUp && ControlBack);

        /// <summary>The fall has reached its end.</summary>
        internal bool FallEnded => Clock >= OneShot.Source.Length;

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
        /// counts as crawling the arc at <paramref name="turnRadius"/>. It moves on <paramref name="maxSeconds"/> at most: a
        /// lying body turns to where it crawls as fast as a standing one (720°/s), which as an arc would race through the loop
        /// (the owner, 2026-12-08: "when I rotate around while crawling the hands jerk a lot").
        /// </summary>
        public static float AdvanceCrawlClock(float time, float distance, float turnDegrees, float crawlSpeed, float turnRadius, float cycle,
            float maxSeconds = float.PositiveInfinity)
        {
            float travelled = Mathf.Abs(distance) + (Mathf.Abs(turnDegrees) * Mathf.Deg2Rad * turnRadius);
            float seconds = Mathf.Min(travelled / Mathf.Max(0.01f, crawlSpeed), Mathf.Max(0f, maxSeconds));
            return Mathf.Repeat(time + seconds, Mathf.Max(0.001f, cycle));
        }

        /// <summary>How much of the crawl a lying body shows at <paramref name="speed"/> m/s turning <paramref name="yawRate"/> °/s.</summary>
        public static float CrawlWeightFor(float speed, float yawRate, float crawlSpeed, float turnRadius)
        {
            return Mathf.Clamp01((speed + (Mathf.Abs(yawRate) * Mathf.Deg2Rad * turnRadius)) / Mathf.Max(0.01f, crawlSpeed));
        }

        /// <summary>True for the first presentation seen, which it takes.</summary>
        internal bool TrySeeFirst(ProceduralPresentation presentation)
        {
            if (_sawPresentation)
            {
                return false;
            }

            _sawPresentation = true;
            _presentation = presentation;
            return true;
        }

        /// <summary>True when the presentation differs from the last seen, which it takes.</summary>
        internal bool TrySeeChange(ProceduralPresentation presentation)
        {
            if (presentation == _presentation)
            {
                return false;
            }

            _presentation = presentation;
            return true;
        }

        /// <summary>Back on its feet with nothing seen (a restart).</summary>
        internal void Reset()
        {
            StandStraightUp();
            _sawPresentation = false;
        }

        internal void StandStraightUp()
        {
            Phase = ProceduralFloorPhase.None;
            Weight = 0f;
            OneShot = null;
            Follow = 0f;
        }

        /// <summary>A ragdoll takes the body: whatever the floor was doing stops.</summary>
        internal void GoRagdolled()
        {
            Phase = ProceduralFloorPhase.Ragdolled;
            FromRagdoll = false;
            Weight = 1f;
            OneShot = null;
            ControlBack = false;
            _fading = false;
            Follow = 0f;
        }

        /// <summary>Starts <paramref name="fall"/>, fading in from the pose the body last showed when it <paramref name="hasPose"/>.</summary>
        internal void StartFall(PreparedAction fall, bool hasPose)
        {
            OneShot = fall;
            Phase = ProceduralFloorPhase.Falling;
            Weight = 1f;
            Clock = 0f;
            SnapshotWeight = hasPose ? 1f : 0f;
            ControlBack = false;
            _fading = false;
            // The controller's cross-fade does not advance the fall on the frame it starts (measured on the twin).
            _startedThisFrame = true;
        }

        /// <summary>True once on the first frame after a fall started.</summary>
        internal bool TakeStartedThisFrame()
        {
            bool started = _startedThisFrame;
            _startedThisFrame = false;
            return started;
        }

        /// <summary>
        /// Moves the fall on, the pose it started from fading out over <paramref name="blendInSeconds"/> (the controller's
        /// cross-fade is the clip's 0.15 s, too quick to read as anything but a snap); returns the clock before.
        /// </summary>
        internal float AdvanceFall(float dt, float blendInSeconds)
        {
            HumanoidAction source = OneShot.Source;
            float before = Clock;
            Clock = Mathf.Min(Clock + dt, source.Length);
            SnapshotWeight = Mathf.MoveTowards(SnapshotWeight, 0f, dt / Mathf.Max(0.001f, blendInSeconds));
            return before;
        }

        /// <summary>The coming blend goes into the lying pose: on the belly, still.</summary>
        internal void TargetLying() => OneShot = null;

        /// <summary>The coming blend goes into <paramref name="getUp"/>'s first frame.</summary>
        internal void TargetGetUp(PreparedAction getUp) => OneShot = getUp;

        /// <summary>Starts a bone blend as <paramref name="phase"/>.</summary>
        internal void StartBlend(ProceduralFloorPhase phase)
        {
            Phase = phase;
            Weight = 1f;
            Blend = 0f;
            ControlBack = false;
            _fading = false;
        }

        internal void ForgetRagdoll() => FromRagdoll = false;

        /// <summary>The blend just started leaves a ragdoll's pose.</summary>
        internal void MarkFromRagdoll()
        {
            FromRagdoll = Phase == ProceduralFloorPhase.BlendingDown || Phase == ProceduralFloorPhase.BlendingUp;
        }

        /// <summary>Moves the bone blend on; at its end the body lies, or its get-up starts.</summary>
        internal void TickBlend(float dt)
        {
            Blend = Mathf.Min(1f, Blend + (dt / GetUpAnimation.BlendInSeconds));
            if (Blend < 1f)
            {
                return;
            }

            FromRagdoll = false;

            if (Phase == ProceduralFloorPhase.BlendingUp)
            {
                // The get-up starts on the frame the blend ends, at its first frame (the Animator's Play does not advance it then).
                Phase = ProceduralFloorPhase.GettingUp;
                Clock = 0f;
                _fading = false;
                return;
            }

            LieDown();
        }

        /// <summary>Into the lying loop, on the belly and still (the frame a blend into it went to).</summary>
        internal void LieDown()
        {
            Phase = ProceduralFloorPhase.Lying;
            Weight = 1f;
            OneShot = null;
            ControlBack = false;
            _fading = false;
            StillTime = 0f;
            CrawlTime = 0f;
            CrawlWeight = 0f;
        }

        /// <summary>
        /// Face down: eases toward <paramref name="targetCrawl"/> of the crawl. Once it has started to crawl it goes all the way
        /// and stays, so a body that stops holds the crawl where its clock stopped rather than easing back to the still pose (the
        /// owner, 2026-12-08: "it feels weird to go back to that idle all the time"); the still pose is the lying pose until the
        /// first crawl. <paramref name="held"/> stops the still pose's loop where it is.
        /// </summary>
        internal void LieFaceDown(float targetCrawl, float crawlBlendSeconds, float dt, bool held = false)
        {
            if (CrawlWeight > 0f)
            {
                targetCrawl = 1f;
            }

            CrawlWeight = Mathf.MoveTowards(CrawlWeight, targetCrawl, dt / Mathf.Max(0.001f, crawlBlendSeconds));
            if (!held)
            {
                StillTime += dt;
            }
        }

        /// <summary>Sets the crawl loop's clock, for a body setting off (<see cref="CrawlStart"/>).</summary>
        internal void StartCrawlAt(float time) => CrawlTime = Mathf.Max(0f, time);

        /// <summary>Moves the crawl loop's clock by the ground covered, <paramref name="maxSeconds"/> at most (<see cref="AdvanceCrawlClock"/>).</summary>
        internal void Crawl(float distance, float turnDegrees, float crawlSpeed, float turnRadius, float cycle, float maxSeconds)
        {
            CrawlTime = AdvanceCrawlClock(CrawlTime, distance, turnDegrees, crawlSpeed, turnRadius, cycle, maxSeconds);
        }

        /// <summary>Moves the get-up on; true on the frame the feet go back to the gait, where it leaves them.</summary>
        internal bool TickGetUp(float dt)
        {
            HumanoidAction source = OneShot.Source;
            Clock = Mathf.Min(Clock + dt, source.Length);
            if (_fading && !ControlBack)
            {
                // The game sees the get-up pass 80% a frame after the Animator does, and hands control back then.
                ControlBack = true;
            }

            bool handBack = false;
            if (!_fading && Clock >= source.BlendOutStart)
            {
                // The controller's exit transition starts: the feet go to the gait where the get-up leaves them, and the stance
                // takes over across the rest.
                _fading = true;
                handBack = true;
            }

            if (_fading)
            {
                Weight = Mathf.MoveTowards(Weight, 0f, dt / Mathf.Max(0.001f, source.BlendOutSeconds));
                if (Weight <= 0f || Clock >= source.Length)
                {
                    StandStraightUp();
                }
            }

            return handBack;
        }

        /// <summary>
        /// Into lying the floor's tilt comes in with the blend, out of it it goes with the blend (the held pose starts
        /// untilted). A ragdoll already lies on the floor as it is, so a get-up from one has no tilt to take off.
        /// </summary>
        internal void UpdateFollow()
        {
            Follow = Phase == ProceduralFloorPhase.Lying ? 1f
                : Phase == ProceduralFloorPhase.BlendingDown ? EasedBlend
                : Phase == ProceduralFloorPhase.BlendingUp && !FromRagdoll ? 1f - EasedBlend
                : 0f;
        }
    }
}
