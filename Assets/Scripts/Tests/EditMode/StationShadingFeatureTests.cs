using System.Linq;
using NUnit.Framework;
using SS3D.Rendering.URP;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EditorTests
{
    public class StationShadingFeatureTests
    {
        private const string RendererPath = "Assets/Settings/URP/SS3D_ForwardPlusRenderer.asset";

        // The station shaders read their lighting from globals this feature publishes. Without it they keep stale
        // values or the HLSL fallback, with no error, so the look must not depend on the AO feature being on.
        [Test]
        public void RendererHasOneActiveStationShadingFeature()
        {
            UniversalRendererData renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);

            Assert.That(renderer.rendererFeatures.OfType<StationShadingFeature>().Count(feature => feature.isActive),
                Is.EqualTo(1));
        }

        [Test]
        public void Publish_DisablingBloomClearsTheGameplayEmissionBoost()
        {
            StationShading shading = ScriptableObject.CreateInstance<StationShading>();
            try
            {
                shading.EmissionBoost.value = 1.5f;
                StationShadingFeature.Publish(shading, true);
                Assert.That(Shader.GetGlobalVector("_SS3DStationFalloff").z, Is.EqualTo(1.5f));

                StationShadingFeature.Publish(shading, false);
                Assert.That(Shader.GetGlobalVector("_SS3DStationFalloff"), Is.EqualTo(shading.ToFalloffParams()));
            }
            finally
            {
                StationShadingFeature.Publish(null);
                Object.DestroyImmediate(shading);
            }
        }

        [Test]
        public void PublishWithoutAVolume_SetsTheStationShadingDefaults()
        {
            StationShadingFeature.Publish(null);

            Assert.That(Shader.GetGlobalVector("_SS3DStationAmbient"), Is.EqualTo(StationShading.DefaultAmbientParams));
            Assert.That(Shader.GetGlobalVector("_SS3DStationLights"), Is.EqualTo(StationShading.DefaultLightParams));
            Assert.That(Shader.GetGlobalVector("_SS3DStationFalloff"), Is.EqualTo(StationShading.DefaultFalloffParams));
        }
    }
}
