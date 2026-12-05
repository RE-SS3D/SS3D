using NUnit.Framework;
using SS3D.Rendering.URP;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SS3D.Tests
{
    /// <summary>
    /// Light fixtures take shadows from walls and doors only (<see cref="ShadowRenderingLayers.Structure"/>); a
    /// flashlight still takes them from everything.
    /// </summary>
    public class FixtureLightShadowTests
    {
        private const string Fixtures = "Assets/Content/WorldObjects/Structures/WallMounts/Lights/";
        private const string Flashlight = "Assets/Content/WorldObjects/Items/Functional/Tools/Generic/FlashlightBlue.prefab";

        [Test]
        public void StructureLayerIsNamed()
        {
            // URP drops unnamed rendering-layer bits, so the bit only works while TagManager names it.
            Assert.AreEqual("StructureShadows", RenderingLayerMask.RenderingLayerToName(3));
            Assert.AreEqual(1u << 3, ShadowRenderingLayers.Structure);
        }

        [TestCase("LightTubeFixture.prefab")]
        [TestCase("LightBulbFixture.prefab")]
        public void FixtureShadowsComeFromStructureOnly(string prefab)
        {
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(Fixtures + prefab);
            Assert.IsNotNull(root, prefab);
            Light[] lights = root.GetComponentsInChildren<Light>(true);
            Assert.IsNotEmpty(lights, prefab + " has a light");
            foreach (Light light in lights)
            {
                if (light.shadows == LightShadows.None)
                {
                    continue;
                }

                UniversalAdditionalLightData data = light.GetComponent<UniversalAdditionalLightData>();
                Assert.IsNotNull(data, $"{prefab}/{light.name} has URP light data");
                Assert.IsTrue(data.customShadowLayers, $"{prefab}/{light.name} uses custom shadow layers");
                Assert.AreEqual(ShadowRenderingLayers.Structure, (uint)data.shadowRenderingLayers,
                    $"{prefab}/{light.name} takes shadows from structure only");

                // URP culls shadow casters by the Light's own mask, which its light data only copies over when the
                // property is set; a prefab edited without that keeps "Everything" and every renderer casts.
                Assert.AreEqual(ShadowRenderingLayers.Structure, (uint)light.renderingLayerMask,
                    $"{prefab}/{light.name}'s Light mask matches its shadow layers");
            }
        }

        [Test]
        public void FlashlightShadowsComeFromEverything()
        {
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(Flashlight);
            Assert.IsNotNull(root);
            foreach (Light light in root.GetComponentsInChildren<Light>(true))
            {
                UniversalAdditionalLightData data = light.GetComponent<UniversalAdditionalLightData>();
                Assert.IsFalse(data != null && data.customShadowLayers, $"{light.name} keeps every shadow caster");
            }
        }

        [Test]
        public void StampingAddsTheStructureBit()
        {
            var root = new GameObject("Wall");
            try
            {
                MeshRenderer renderer = root.AddComponent<MeshRenderer>();
                renderer.renderingLayerMask = 1u;
                ShadowRenderingLayers.StampStructure(root);
                Assert.AreEqual(1u | ShadowRenderingLayers.Structure, renderer.renderingLayerMask);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
