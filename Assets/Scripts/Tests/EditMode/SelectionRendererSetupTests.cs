using System.Linq;
using NUnit.Framework;
using SS3D.Rendering.URP;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EditorTests
{
    /// <summary>
    /// The renderer asset carries a working selection pick feature. Nothing rewires it on load any more (the URP migration
    /// scripts are gone), so this is what notices a lost or broken one: without it nothing can be clicked.
    /// </summary>
    public class SelectionRendererSetupTests
    {
        private const string RendererPath = "Assets/Settings/URP/SS3D_ForwardPlusRenderer.asset";

        [Test]
        public void Renderer_HasOneSelectionFeature_WithItsShader_AndAMatchingRecoveryMap()
        {
            UniversalRendererData renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            Assert.NotNull(renderer, RendererPath);
            CollectionAssert.AllItemsAreNotNull(renderer.rendererFeatures, "a feature whose script is missing");

            SelectionPickRendererFeature pick = renderer.rendererFeatures.OfType<SelectionPickRendererFeature>().Single();
            SerializedProperty shader = new SerializedObject(pick).FindProperty("_selectionShader");
            Assert.That(shader.objectReferenceValue, Is.InstanceOf<Shader>(), "the selection shader is assigned");

            SerializedProperty map = new SerializedObject(renderer).FindProperty("m_RendererFeatureMap");
            Assert.AreEqual(renderer.rendererFeatures.Count, map.arraySize);
            for (int i = 0; i < map.arraySize; i++)
            {
                Assert.IsTrue(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(renderer.rendererFeatures[i], out string _, out long id));
                Assert.AreEqual(id, map.GetArrayElementAtIndex(i).longValue, "Feature recovery map must match the active list.");
            }
        }
    }
}
