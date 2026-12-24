using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// How much work a procedural body gets on this peer: how often it poses afresh (between, it holds its last pose, carried
    /// by the root) and whether its fingers are posed. The body this player drives and the bodies large on screen get
    /// everything; small, distant and unseen ones less. A dedicated server poses 12 times a second without fingers: its hit
    /// tests see limbs up to 83 ms old on a body that is where it is now, a trade the owner made for the server's cost. A
    /// host never poses any body less often than the tick.
    /// </summary>
    public static class ProceduralDetail
    {
        /// <summary>A standing body's height, metres, for its share of the screen.</summary>
        private const float BodyHeight = 1.8f;
        /// <summary>A body at least this tall on screen (share of the screen's height) gets every frame and its fingers.</summary>
        public const float LargeOnScreen = 0.12f;
        /// <summary>A large body stays one until it is this much smaller, so one near the limit does not switch back and forth.</summary>
        private const float StaysLarge = 0.85f;
        public const float SmallOnScreen = 0.05f;
        public const float TickSeconds = 1f / 30f;
        public const float ServerSeconds = 1f / 12f;
        public const float SmallSeconds = 1f / 20f;
        public const float UnseenSeconds = 1f / 10f;

        public readonly struct Level
        {
            public Level(float interval, bool fingers)
            {
                Interval = interval;
                Fingers = fingers;
            }

            /// <summary>Seconds between full poses; 0 poses every frame.</summary>
            public float Interval { get; }
            public bool Fingers { get; }
        }

        /// <summary>
        /// <paramref name="screenShare"/> is the body's height on screen as a share of the screen's (<see cref="ScreenShare"/>);
        /// negative off screen. <paramref name="serverBody"/>: this peer is the server, which tests hits against the pose.
        /// <paramref name="wasLarge"/>: the body counted as large until now.
        /// </summary>
        public static Level For(bool driven, bool dedicatedServer, bool serverBody, float screenShare, bool wasLarge = false)
        {
            if (dedicatedServer)
            {
                return new Level(ServerSeconds, false);
            }

            if (driven || screenShare >= (wasLarge ? LargeOnScreen * StaysLarge : LargeOnScreen))
            {
                return new Level(0f, true);
            }

            float interval = screenShare >= SmallOnScreen ? TickSeconds : screenShare >= 0f ? SmallSeconds : UnseenSeconds;
            return new Level(serverBody ? Mathf.Min(interval, TickSeconds) : interval, false);
        }

        /// <summary>The share of the screen's height a body standing at <paramref name="feet"/> covers, or -1 off screen.</summary>
        public static float ScreenShare(Camera camera, Vector3 feet)
        {
            Vector3 middle = feet + (Vector3.up * (BodyHeight * 0.5f));
            Vector3 viewport = camera.WorldToViewportPoint(middle);
            // A margin round the screen, so a body half in view counts.
            if (viewport.z <= 0f || viewport.x < -0.2f || viewport.x > 1.2f || viewport.y < -0.3f || viewport.y > 1.3f)
            {
                return -1f;
            }

            float halfHeight = camera.orthographic ? camera.orthographicSize : viewport.z * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            return BodyHeight / Mathf.Max(0.01f, 2f * halfHeight);
        }
    }
}
