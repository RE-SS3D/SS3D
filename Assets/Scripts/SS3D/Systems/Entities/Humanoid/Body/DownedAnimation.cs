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
            /// <summary>The take in the file; the frames below count on the file's one timeline.</summary>
            public readonly string Take;
            public readonly string ClipName;
            public readonly int FirstFrame;
            public readonly int LastFrame;
            public readonly bool Loop;

            public Clip(string stateName, string file, string take, string clipName, int firstFrame, int lastFrame, bool loop)
            {
                StateName = stateName;
                File = file;
                Take = take;
                ClipName = clipName;
                FirstFrame = firstFrame;
                LastFrame = lastFrame;
                Loop = loop;
            }
        }

        /// <summary>SS3D's hand-keyed crawl and prone set (Probably Not, Maya), on the Human's own avatar.</summary>
        private const string HandKeyedProne = "Probably Not/Locomotion/HumanCrawlProneSetDef.fbx";

        /// <summary>How fast a planted hand slides back in <see cref="Crawl"/>, an in-place take: the speed it crawls at, m/s.</summary>
        public const float CrawlClipSpeed = 0.388f;

        /// <summary>The first frame of the start of the prone crawl, held: flat on the belly, both arms ahead, the head down.</summary>
        public static readonly Clip Still = new(
            "", HandKeyedProne, "ProneNorth_Start", "ProneStill", 140, 141, true);

        /// <summary>The prone crawl, in place: arm over arm on the forearms, the head up, the legs dragging.</summary>
        public static readonly Clip Crawl = new(
            "", HandKeyedProne, "ProneNorth", "ProneNorth", 150, 190, true);
    }
}
