using NUnit.Framework;
using SS3D.Systems.Settings;

namespace EditorTests
{
    public class PlayerDisplayPlanTests
    {
        [TestCase(true, 0, 1, -1)]
        [TestCase(true, 144, 1, -1)]
        [TestCase(false, 0, 0, -1)]
        [TestCase(false, 60, 0, 60)]
        public void VSyncWinsOverTheFrameCap(bool vSync, int frameCap, int vSyncCount, int targetFrameRate)
        {
            FramePacing pacing = PlayerDisplayPlan.Pace(vSync, frameCap);

            Assert.That((pacing.VSyncCount, pacing.TargetFrameRate), Is.EqualTo((vSyncCount, targetFrameRate)));
        }

        [Test]
        public void PickingLowMovesUntouchedRowsToTheCheapDefaultsAndLeavingItMovesThemBack()
        {
            PlayerDisplaySettings display = new();

            PlayerDisplayPlan.ChangeTier(display, PlayerQualityTier.Low, weakCard: false);

            Assert.That(display.Quality, Is.EqualTo(PlayerQualityTier.Low));
            Assert.That((display.RenderScale, display.Upscaler, display.AntiAliasing),
                Is.EqualTo((0.67f, PlayerUpscaler.Fsr1, PlayerAntiAliasing.Fxaa)));

            PlayerDisplayPlan.ChangeTier(display, PlayerQualityTier.High, weakCard: false);

            PlayerDisplaySettings firstLaunch = new();
            Assert.That((display.RenderScale, display.Upscaler, display.AntiAliasing),
                Is.EqualTo((firstLaunch.RenderScale, firstLaunch.Upscaler, firstLaunch.AntiAliasing)));
        }

        [TestCase("AMD Radeon HD 8570D", 754, PlayerQualityTier.Low)]
        [TestCase("Intel(R) HD Graphics 4000 (IVB GT2)", 1536, PlayerQualityTier.Low)]
        [TestCase("Intel(R) UHD Graphics 620", 8100, PlayerQualityTier.Low)]
        [TestCase("Intel(R) Graphics", 8078, PlayerQualityTier.Low)]
        [TestCase("Intel(R) Graphics (ADL-N)", 23800, PlayerQualityTier.Low)]
        [TestCase("AMD Radeon(TM) Graphics", 3757, PlayerQualityTier.Low)]
        [TestCase("AMD Radeon(TM) Vega 8 Graphics", 4096, PlayerQualityTier.Low)]
        [TestCase("AMD Radeon RX Vega 56", 8176, PlayerQualityTier.High)]
        [TestCase("AMD Radeon 780M Graphics", 8192, PlayerQualityTier.High)]
        [TestCase("Intel(R) Arc(TM) A770 Graphics", 16256, PlayerQualityTier.High)]
        [TestCase("NVIDIA GeForce GTX 1650 Ti", 3935, PlayerQualityTier.High)]
        [TestCase("AMD Custom GPU 0405 (RADV VANGOGH)", 6144, PlayerQualityTier.High)]
        [TestCase("AMD Radeon RX 6950 XT", 16384, PlayerQualityTier.High)]
        [TestCase(null, 0, PlayerQualityTier.High)]
        public void AWeakGraphicsCardStartsOnLow(string gpu, int vramMb, PlayerQualityTier tier)
        {
            PlayerDisplaySettings display = PlayerDisplayPlan.FirstLaunch(gpu, vramMb);

            Assert.That(display.Quality, Is.EqualTo(tier));
            Assert.That(display.RenderScale, Is.EqualTo(PlayerDisplayPlan.DefaultsFor(tier, weakCard: false).RenderScale));
        }

        [Test]
        public void ChangingTheTierKeepsWhatThePlayerChose()
        {
            PlayerDisplaySettings display = new() { RenderScale = 0.5f, AntiAliasing = PlayerAntiAliasing.Off };

            PlayerDisplayPlan.ChangeTier(display, PlayerQualityTier.Low, weakCard: false);

            Assert.That((display.RenderScale, display.Upscaler, display.AntiAliasing),
                Is.EqualTo((0.5f, PlayerUpscaler.Fsr1, PlayerAntiAliasing.Off)));
        }

        [Test]
        public void EveryTiersRenderScaleIsOneTheSettingsOffer([Values] PlayerQualityTier tier)
        {
            Assert.That(PlayerDisplaySettings.RenderScales, Does.Contain(PlayerDisplayPlan.DefaultsFor(tier, weakCard: false).RenderScale));
        }

        [Test]
        public void AWeakCardUpscalesWithFsr1OnEveryTier([Values] PlayerQualityTier tier)
        {
            Assert.That(PlayerDisplayPlan.DefaultsFor(tier, weakCard: true).Upscaler, Is.EqualTo(PlayerUpscaler.Fsr1));
        }

        [Test]
        public void StpPickedOnAWeakCardSurvivesFullScaleAndATierChange()
        {
            PlayerDisplaySettings display = PlayerDisplayPlan.FirstLaunch("Intel(R) Graphics", 8078);
            display.Upscaler = PlayerUpscaler.Stp;
            display.RenderScale = 1f;

            PlayerDisplayPlan.ChangeTier(display, PlayerQualityTier.Medium, weakCard: true);
            display.RenderScale = 0.77f;
            PlayerDisplayPlan.ChangeTier(display, PlayerQualityTier.Low, weakCard: true);

            Assert.That((display.RenderScale, display.Upscaler), Is.EqualTo((0.77f, PlayerUpscaler.Stp)));
        }

        [TestCase(1, true, 1f, PlayerUpscaler.Fsr1, TestName = "An old file's unused STP on a weak card")]
        [TestCase(1, true, 0.77f, PlayerUpscaler.Stp, TestName = "An old file's STP that ran")]
        [TestCase(1, false, 1f, PlayerUpscaler.Stp, TestName = "An old file on a strong card")]
        [TestCase(2, true, 1f, PlayerUpscaler.Stp, TestName = "STP picked at full scale since")]
        public void OnlyAnUnusedStpFromAnOldFileIsReplaced(int version, bool weakCard, float scale, PlayerUpscaler upscaler)
        {
            PlayerDisplaySettings display = new() { RenderScale = scale, Upscaler = PlayerUpscaler.Stp };

            PlayerDisplayPlan.Migrate(display, version, weakCard);

            Assert.That((display.RenderScale, display.Upscaler), Is.EqualTo((scale, upscaler)));
        }

        [Test]
        public void OnlyLowGoesWithoutBloom([Values] PlayerQualityTier tier)
        {
            Assert.That(PlayerDisplayPlan.HasBloom(tier), Is.EqualTo(tier != PlayerQualityTier.Low));
        }

        [Test]
        public void FullRenderScaleUsesNoUpscalerAndLeavesAntiAliasingFree()
        {
            PlayerDisplaySettings display = new() { RenderScale = 1f, Upscaler = PlayerUpscaler.Stp, AntiAliasing = PlayerAntiAliasing.Fxaa };

            RenderPlan plan = PlayerDisplayPlan.Resolve(display, stpSupported: true);

            Assert.That(plan.Upscaler, Is.Null);
            Assert.That(plan.AntiAliasing, Is.EqualTo(PlayerAntiAliasing.Fxaa));
            Assert.That(plan.AntiAliasingLocked, Is.False);
        }

        [Test]
        public void StpBelowFullScaleForcesTaaAndLocksTheChoice()
        {
            PlayerDisplaySettings display = new() { RenderScale = 0.67f, Upscaler = PlayerUpscaler.Stp, AntiAliasing = PlayerAntiAliasing.Smaa };

            RenderPlan plan = PlayerDisplayPlan.Resolve(display, stpSupported: true);

            Assert.That(plan.RenderScale, Is.EqualTo(0.67f));
            Assert.That(plan.Upscaler, Is.EqualTo(PlayerUpscaler.Stp));
            Assert.That(plan.AntiAliasing, Is.EqualTo(PlayerAntiAliasing.Taa));
            Assert.That(plan.AntiAliasingLocked, Is.True);
        }

        [Test]
        public void StpFallsBackToFsr1WhenUnsupported()
        {
            PlayerDisplaySettings display = new() { RenderScale = 0.5f, Upscaler = PlayerUpscaler.Stp, AntiAliasing = PlayerAntiAliasing.Smaa };

            RenderPlan plan = PlayerDisplayPlan.Resolve(display, stpSupported: false);

            Assert.That(plan.Upscaler, Is.EqualTo(PlayerUpscaler.Fsr1));
            Assert.That(plan.AntiAliasing, Is.EqualTo(PlayerAntiAliasing.Smaa));
            Assert.That(plan.AntiAliasingLocked, Is.False);
        }

        [TestCase(PlayerUpscaler.Fsr1)]
        [TestCase(PlayerUpscaler.Bilinear)]
        public void OtherUpscalersKeepTheChosenAntiAliasing(PlayerUpscaler upscaler)
        {
            PlayerDisplaySettings display = new() { RenderScale = 0.77f, Upscaler = upscaler, AntiAliasing = PlayerAntiAliasing.Off };

            RenderPlan plan = PlayerDisplayPlan.Resolve(display, stpSupported: true);

            Assert.That(plan.Upscaler, Is.EqualTo(upscaler));
            Assert.That(plan.AntiAliasing, Is.EqualTo(PlayerAntiAliasing.Off));
        }
    }
}
