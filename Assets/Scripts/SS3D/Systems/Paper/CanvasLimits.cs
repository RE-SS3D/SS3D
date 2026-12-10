namespace SS3D.Systems.Paper
{
    /// <summary>
    /// The guard rails on canvas editing, so a page or a player can't flood the server, the wire or a client's
    /// GPU. The server enforces the size and rate limits (<see cref="CanvasEditRules"/>,
    /// <see cref="CanvasRateLimiter"/>); clients enforce the render budget (<see cref="CanvasBaker"/>).
    /// </summary>
    public static class CanvasLimits
    {
        /// <summary>Text on one side, all boxes together (tg allows 5000 on its single side).</summary>
        public const int MaxCharsPerSide = 2000;

        /// <summary>Edits on one side, of every kind.</summary>
        public const int MaxOpsPerSide = 96;

        /// <summary>Stroke and line points on one side, all strokes together.</summary>
        public const int MaxPointsPerSide = 4096;

        public const int MaxPointsPerStroke = 512;

        public const int MaxStampsPerSide = 16;

        /// <summary>Edits in one Confirm.</summary>
        public const int MaxOpsPerCommit = 32;

        /// <summary>The packed draft a client may send in one Confirm.</summary>
        public const int MaxCommitBytes = 16 * 1024;

        /// <summary>The packed side the server will keep and send (a full side is about 20 KB).</summary>
        public const int MaxSideBytes = 48 * 1024;

        /// <summary>Per connection: Confirms allowed back to back before the rate applies.</summary>
        public const int CommitBurst = 4;

        /// <summary>Per connection: one more Confirm is allowed every this many seconds (about 20 a minute).</summary>
        public const float CommitRefillSeconds = 3f;

        /// <summary>Per canvas: the least time between two accepted edits, from anyone.</summary>
        public const float MinSecondsBetweenCanvasEdits = 0.5f;

        /// <summary>An edit session the client never confirms or closes is dropped after this long.</summary>
        public const float EditSessionSeconds = 600f;

        /// <summary>
        /// How far the writing arm's shoulder (<c>Hand.ReachOrigin</c>) may be from the page when they confirm. The session
        /// opened within the hand's own reach; this is how far a writer may drift while writing before the confirm is refused.
        /// </summary>
        public const float MaxWriteDistance = 2f;

        public const byte MinTextSize = 12;

        public const byte MaxTextSize = 120;

        public const byte MinStrokeWidth = 1;

        public const byte MaxStrokeWidth = 48;

        /// <summary>The smallest text box, in page units.</summary>
        public const ushort MinBoxSide = 24;

        /// <summary>Client: canvas sides drawn into textures per frame.</summary>
        public const int MaxBakesPerFrame = 1;

        /// <summary>
        /// Client: baked side textures kept at once; the least recently seen are freed and redrawn on sight. A soft cap:
        /// a texture seen within <see cref="OnScreenSeconds"/> is never freed, so with more written pages than this on
        /// screen the pool grows rather than redrawing pages still in view.
        /// </summary>
        public const int MaxBakedTextures = 48;

        /// <summary>Client: a side texture touched this recently counts as on screen (surfaces touch theirs every 0.25 s).</summary>
        public const float OnScreenSeconds = 1f;

        /// <summary>Client: a page further from the camera than this is not drawn until it comes closer.</summary>
        public const float MaxBakeDistance = 12f;
    }
}
