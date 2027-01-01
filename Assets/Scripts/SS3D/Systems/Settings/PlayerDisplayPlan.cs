using System;

namespace SS3D.Systems.Settings
{
    public readonly struct FramePacing
    {
        public readonly int VSyncCount;
        public readonly int TargetFrameRate;

        public FramePacing(int vSyncCount, int targetFrameRate)
        {
            VSyncCount = vSyncCount;
            TargetFrameRate = targetFrameRate;
        }
    }

    public readonly struct RenderPlan
    {
        public readonly float RenderScale;
        public readonly PlayerUpscaler? Upscaler;
        public readonly PlayerAntiAliasing AntiAliasing;
        public readonly bool AntiAliasingLocked;

        public RenderPlan(float renderScale, PlayerUpscaler? upscaler, PlayerAntiAliasing antiAliasing, bool locked)
        {
            RenderScale = renderScale;
            Upscaler = upscaler;
            AntiAliasing = antiAliasing;
            AntiAliasingLocked = locked;
        }
    }

    /// <summary>Where the rendering rows beside the quality preset start on one tier.</summary>
    public readonly struct TierDefaults
    {
        public readonly float RenderScale;
        public readonly PlayerUpscaler Upscaler;
        public readonly PlayerAntiAliasing AntiAliasing;

        public TierDefaults(float renderScale, PlayerUpscaler upscaler, PlayerAntiAliasing antiAliasing)
        {
            RenderScale = renderScale;
            Upscaler = upscaler;
            AntiAliasing = antiAliasing;
        }
    }

    /// <summary>Pure rules from Display settings to engine values (Decisions 5–7), testable without a GPU.</summary>
    public static class PlayerDisplayPlan
    {
        /// <summary>VSync on ignores the cap; Unity's targetFrameRate -1 means uncapped.</summary>
        public static FramePacing Pace(bool vSync, int frameCap) =>
            vSync ? new FramePacing(1, -1) : new FramePacing(0, frameCap > 0 ? frameCap : -1);

        /// <summary>
        /// Low is for weak graphics cards and may look softer (owner, 2026-12-23): it renders fewer pixels and takes the cheap
        /// upscaler and anti-aliasing. Every other tier starts at full resolution, with STP as its upscaler except on a weak
        /// card (<see cref="IsWeakCard"/>): there STP costs about what the lower resolution saves, so it gets FSR 1.
        /// </summary>
        public static TierDefaults DefaultsFor(PlayerQualityTier tier, bool weakCard) => tier == PlayerQualityTier.Low
            ? new TierDefaults(0.67f, PlayerUpscaler.Fsr1, PlayerAntiAliasing.Fxaa)
            : new TierDefaults(1f, weakCard ? PlayerUpscaler.Fsr1 : PlayerUpscaler.Stp, PlayerAntiAliasing.Smaa);

        /// <summary>A graphics card with less memory than this starts on Low: 2 GB cards and older integrated graphics.</summary>
        public const int LowTierBelowVramMb = 2560;

        /// <summary>The Display defaults for a graphics card: Low on a weak one, else the first-launch values as they are.</summary>
        public static PlayerDisplaySettings FirstLaunch(string gpu, int vramMb)
        {
            PlayerDisplaySettings display = new();
            if (IsWeakCard(gpu, vramMb)) ChangeTier(display, PlayerQualityTier.Low, weakCard: true);
            return display;
        }

        /// <summary>
        /// Little memory of its own, or integrated. Intel's (U)HD Graphics count by name, because they may report shared
        /// system memory as their own. The same goes for <see cref="IsIntegrated"/>.
        /// </summary>
        public static bool IsWeakCard(string gpu, int vramMb) => vramMb is > 0 and < LowTierBelowVramMb
            || (gpu != null && (gpu.Contains("HD Graphics", StringComparison.OrdinalIgnoreCase) || IsIntegrated(gpu)));

        /// <summary>
        /// Integrated graphics that go by a bare name: "Intel(R) Graphics" (N-series), "AMD Radeon(TM) Graphics" and
        /// "Vega 8 Graphics". Newer ones with a model number (Radeon 780M, Arc) and the Steam Deck are fast enough for High.
        /// </summary>
        private static bool IsIntegrated(string gpu)
        {
            string name = gpu.Replace("(R)", string.Empty).Replace("(TM)", string.Empty);
            return name.Contains("Intel Graphics", StringComparison.OrdinalIgnoreCase)
                || name.Contains("AMD Radeon Graphics", StringComparison.OrdinalIgnoreCase)
                || (name.Contains("Vega", StringComparison.OrdinalIgnoreCase)
                    && name.Contains("Graphics", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Picks <paramref name="tier"/>. A row still at the old tier's default moves to the new one's; a value the player
        /// chose stays.
        /// </summary>
        public static void ChangeTier(PlayerDisplaySettings display, PlayerQualityTier tier, bool weakCard)
        {
            DropUnusedStp(display, weakCard);
            TierDefaults from = DefaultsFor(display.Quality, weakCard);
            TierDefaults to = DefaultsFor(tier, weakCard);
            display.Quality = tier;
            if (display.RenderScale == from.RenderScale) display.RenderScale = to.RenderScale;
            if (display.Upscaler == from.Upscaler) display.Upscaler = to.Upscaler;
            if (display.AntiAliasing == from.AntiAliasing) display.AntiAliasing = to.AntiAliasing;
        }

        /// <summary>Picks a render scale, which turns the upscaler on below 100 %.</summary>
        public static void ChangeRenderScale(PlayerDisplaySettings display, float scale, bool weakCard)
        {
            if (scale < 1f) DropUnusedStp(display, weakCard);
            display.RenderScale = scale;
        }

        /// <summary>
        /// Settings saved on a weak card before FSR 1 was its default hold STP without the player having picked it. At 100 %
        /// it never ran, so nothing they have seen changes.
        /// </summary>
        private static void DropUnusedStp(PlayerDisplaySettings display, bool weakCard)
        {
            if (weakCard && display.RenderScale >= 1f && display.Upscaler == PlayerUpscaler.Stp) display.Upscaler = PlayerUpscaler.Fsr1;
        }

        /// <summary>The glow around bright things; Low goes without.</summary>
        public static bool HasBloom(PlayerQualityTier tier) => tier != PlayerQualityTier.Low;

        /// <summary>
        /// The upscaler only runs below 100 %. STP needs SM5 compute and falls back to FSR 1; while STP runs it forces
        /// TAA, so the AA choice is shown locked.
        /// </summary>
        public static RenderPlan Resolve(PlayerDisplaySettings display, bool stpSupported)
        {
            if (display.RenderScale >= 1f) return new RenderPlan(1f, null, display.AntiAliasing, false);

            PlayerUpscaler upscaler = display.Upscaler == PlayerUpscaler.Stp && !stpSupported ? PlayerUpscaler.Fsr1 : display.Upscaler;
            bool stp = upscaler == PlayerUpscaler.Stp;
            return new RenderPlan(display.RenderScale, upscaler, stp ? PlayerAntiAliasing.Taa : display.AntiAliasing, stp);
        }
    }
}
