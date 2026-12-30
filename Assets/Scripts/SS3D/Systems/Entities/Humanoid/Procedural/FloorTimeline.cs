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
        /// <summary>The belly-down lying pose's loop (<see cref="DownedAnimation.Still"/>, which the controller's Crawl tree plays at Speed 0).</summary>
        public const string DownedStillActionName = "Downed Still";

        /// <summary>The crawl loop (<see cref="DownedAnimation.Crawl"/>, which the controller's Crawl tree plays at full crawl speed).</summary>
        public const string DownedCrawlActionName = "Downed Crawl";

        private bool _sawPresentation;
        private ProceduralPresentation _presentation;

        internal ProceduralFloorPhase Phase { get; private set; }

        /// <summary>How much of the body the floor pose holds (1 from going down until the body stands again).</summary>
        internal float Weight { get; private set; }

        /// <summary>The running get-up's name, or null.</summary>
        internal string GetUpName { get; private set; }

        private GetUpAnimation.Clip _getUp;

        /// <summary>The running get-up's clock, seconds since the body started to get up.</summary>
        internal float Clock { get; private set; }

        /// <summary>The running bone blend, 0 to 1, by its clock.</summary>
        internal float Blend { get; private set; }

        /// <summary>The running bone blend as drawn: eased in and out, so the pose sets off and arrives without a jolt.</summary>
        internal float EasedBlend => ProceduralMath.SmoothStep(0f, 1f, Blend);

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
        /// return; not while it blends or gets up.
        /// </summary>
        internal bool BodyCanMove => Phase == ProceduralFloorPhase.None || Phase == ProceduralFloorPhase.Lying
            || (Phase == ProceduralFloorPhase.GettingUp && ControlBack);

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
            GetUpName = null;
            Follow = 0f;
        }

        /// <summary>A ragdoll takes the body: whatever the floor was doing stops.</summary>
        internal void GoRagdolled()
        {
            Phase = ProceduralFloorPhase.Ragdolled;
            FromRagdoll = false;
            Weight = 1f;
            GetUpName = null;
            ControlBack = false;
            Follow = 0f;
        }

        /// <summary>Starts the bone blend into the lying pose: on the belly, still.</summary>
        internal void StartBlendDown()
        {
            Phase = ProceduralFloorPhase.BlendingDown;
            GetUpName = null;
            Weight = 1f;
            Blend = 0f;
            ControlBack = false;
            FromRagdoll = false;
        }

        /// <summary>The blend or get-up just started leaves a ragdoll's pose.</summary>
        internal void MarkFromRagdoll()
        {
            FromRagdoll = Phase == ProceduralFloorPhase.BlendingDown || Phase == ProceduralFloorPhase.GettingUp;
        }

        /// <summary>Moves the bone blend on; at its end the body lies.</summary>
        internal void TickBlend(float dt)
        {
            Blend = Mathf.Min(1f, Blend + (dt / GetUpAnimation.BlendInSeconds));
            if (Blend < 1f)
            {
                return;
            }

            FromRagdoll = false;
            LieDown();
        }

        /// <summary>Into the lying loop, on the belly and still (the frame a blend into it went to).</summary>
        internal void LieDown()
        {
            Phase = ProceduralFloorPhase.Lying;
            Weight = 1f;
            GetUpName = null;
            ControlBack = false;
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

        /// <summary>The body gets up as <paramref name="getUp"/> times it.</summary>
        internal void StartGetUp(GetUpAnimation.Clip getUp)
        {
            _getUp = getUp;
            GetUpName = getUp.StateName;
            Phase = ProceduralFloorPhase.GettingUp;
            Weight = 1f;
            Clock = 0f;
            ControlBack = false;
            FromRagdoll = false;
        }

        /// <summary>Moves the get-up on; the body stands at its end, in the stance already.</summary>
        internal void TickGetUp(float dt)
        {
            // The game sees its Animator pass the mark a frame after it does, and hands control back then.
            ControlBack = Clock >= _getUp.ControlBackSeconds;
            Clock += dt;
            if (Clock >= _getUp.TotalSeconds)
            {
                StandStraightUp();
            }
        }

        /// <summary>
        /// Into lying the floor's tilt comes in with the blend. A get-up starts from the pose as shown, tilt and all.
        /// </summary>
        internal void UpdateFollow()
        {
            Follow = Phase == ProceduralFloorPhase.Lying ? 1f
                : Phase == ProceduralFloorPhase.BlendingDown ? EasedBlend
                : 0f;
        }
    }
}
