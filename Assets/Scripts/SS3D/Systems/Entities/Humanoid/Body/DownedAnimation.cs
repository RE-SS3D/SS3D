namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Downed clips on the Full Body Override layer (health.md §4). The editor rebuild imports and trims them from this
    /// table and builds the states. <see cref="Ragdoll"/> blends a ragdoll into the belly-down lying state, whichever way the
    /// body landed.
    /// </summary>
    public static class DownedAnimation
    {
        /// <summary>Full Body Override in HumanCharacterAnimator. <c>AnimationOrchestrator</c> weights it 1 while Crawling.</summary>
        public const int Layer = 3;

        /// <summary>Belly down: a 1D blend on Speed from <see cref="Still"/> (0) to <see cref="Crawl"/> (walk speed).</summary>
        public const string CrawlState = "Crawl";

        public readonly struct Clip
        {
            /// <summary>Full Body Override state name; empty for a clip used only inside the crawl blend.</summary>
            public readonly string StateName;
            /// <summary>Path relative to Assets/Art/Animations.</summary>
            public readonly string File;
            public readonly string ClipName;
            public readonly int FirstFrame;
            public readonly int LastFrame;
            public readonly bool Loop;

            public Clip(string stateName, string file, string clipName, int firstFrame, int lastFrame, bool loop)
            {
                StateName = stateName;
                File = file;
                ClipName = clipName;
                FirstFrame = firstFrame;
                LastFrame = lastFrame;
                Loop = loop;
            }
        }

        /// <summary>The end of Mixamo "Dying" (it folds onto its belly by frame ~99), held: the belly-down pose while not crawling.</summary>
        public static readonly Clip Still = new(
            "", "Downed/X Bot@Dying.fbx", "Mix_DownedStill", 106, 132, true);

        // Shooter Pack "zombie crawl": flat on the belly, pulling with the arms, legs dragging. 0.38 m/s in place.
        public static readonly Clip Crawl = new(
            "", "Downed/X Bot@Zombie Crawl.fbx", "Mix_ZombieCrawl", 0, 154, true);
    }
}
