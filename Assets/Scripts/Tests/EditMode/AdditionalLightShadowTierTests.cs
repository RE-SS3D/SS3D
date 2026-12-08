using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EditorTests
{
    /// <summary>
    /// Fixture and flashlight shadows are off on every tier: zoomed out they cost about a quarter of the frame
    /// (rendering-quality-tiers.md). A retuned tier must not quietly bring the cost back.
    /// </summary>
    public class AdditionalLightShadowTierTests
    {
        [Test]
        public void NoQualityTier_TurnsAdditionalLightShadowsOn()
        {
            Assert.Greater(QualitySettings.count, 0, "QualitySettings has levels");
            for (int i = 0; i < QualitySettings.count; i++)
            {
                UniversalRenderPipelineAsset asset = QualitySettings.GetRenderPipelineAssetAt(i) as UniversalRenderPipelineAsset;
                Assert.IsNotNull(asset, $"{QualitySettings.names[i]} has a URP asset");
                Assert.IsFalse(asset.supportsAdditionalLightShadows, $"{QualitySettings.names[i]} ({asset.name}) turns fixture shadows on");
            }
        }
    }
}
