using NUnit.Framework;
using SS3D.Systems.ScreenEffects;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EditorTests
{
    /// <summary>
    /// The screen-effects Volume overrides only the ColorAdjustments parameters a frame drives, so the gameplay grade's
    /// own contrast and colour filter show through under saturation-only cues (shock, sodium rooms).
    /// </summary>
    public class ScreenEffectColorAdjustmentsTests
    {
        private ColorAdjustments _adjustments;

        [SetUp]
        public void SetUp() => _adjustments = ScriptableObject.CreateInstance<ColorAdjustments>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_adjustments);

        [Test]
        public void ShockLevelSaturationLeavesContrastToTheGrade()
        {
            ScreenEffectsSubSystem.ApplyColorAdjustments(_adjustments, saturation: -60f, contrast: 0f, postExposure: 0f);

            Assert.IsTrue(_adjustments.active);
            Assert.IsTrue(_adjustments.saturation.overrideState);
            Assert.IsFalse(_adjustments.contrast.overrideState);
            Assert.IsFalse(_adjustments.postExposure.overrideState);
            Assert.IsFalse(_adjustments.colorFilter.overrideState);
        }

        [Test]
        public void UnconsciousDrivesContrast()
        {
            ScreenEffectsSubSystem.ApplyColorAdjustments(_adjustments, saturation: -100f, contrast: -75f, postExposure: 0f);

            Assert.IsTrue(_adjustments.contrast.overrideState);
            Assert.AreEqual(-75f, _adjustments.contrast.value);
        }

        [Test]
        public void ScorchingHeatRaisesSaturation()
        {
            ScreenEffectsSubSystem.ApplyColorAdjustments(_adjustments, saturation: 15f, contrast: 0f, postExposure: 0.4f);

            Assert.IsTrue(_adjustments.saturation.overrideState);
            Assert.AreEqual(15f, _adjustments.saturation.value);
            Assert.IsTrue(_adjustments.postExposure.overrideState);
        }

        [Test]
        public void NothingDrivenTurnsTheOverrideOff()
        {
            ScreenEffectsSubSystem.ApplyColorAdjustments(_adjustments, saturation: -60f, contrast: 0f, postExposure: 0f);
            ScreenEffectsSubSystem.ApplyColorAdjustments(_adjustments, saturation: 0f, contrast: 0f, postExposure: 0f);

            Assert.IsFalse(_adjustments.active);
            Assert.IsFalse(_adjustments.saturation.overrideState);
        }
    }
}
