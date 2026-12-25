using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EditorTests
{
    /// <summary>
    /// The GPU Resident Drawer draws station meshes on every tier (about +25 % fps zoomed out on Firststation).
    /// It skips, without any error, renderers whose shader has no DOTS instancing variant, and needs the
    /// BatchRendererGroup variants kept in builds.
    /// </summary>
    public class GpuResidentDrawerTests
    {
        private const string ShaderFolder = "Assets/Content/Resources/Simple Toon/Shaders/";
        private const string DotsInclude = "#include_with_pragmas \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl\"";

        [Test]
        public void EveryQualityTier_TurnsTheDrawerOn()
        {
            for (int i = 0; i < QualitySettings.count; i++)
            {
                UniversalRenderPipelineAsset asset = QualitySettings.GetRenderPipelineAssetAt(i) as UniversalRenderPipelineAsset;
                Assert.IsNotNull(asset, $"{QualitySettings.names[i]} has a URP asset");
                // 1 = GPUResidentDrawerMode.InstancedDrawing (the enum lives in an assembly the tests don't reference).
                Assert.AreEqual(1, new SerializedObject(asset).FindProperty("m_GPUResidentDrawerMode").intValue, $"{QualitySettings.names[i]} ({asset.name}): GPU Resident Drawer on");
            }
        }

        [Test]
        public void BatchRendererGroupVariants_AreKept()
        {
            SerializedObject settings = new(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            Assert.AreEqual(
                (int)BatchRendererGroupStrippingMode.KeepAll,
                settings.FindProperty("m_BrgStripping").intValue,
                "Graphics settings: BatchRendererGroup Variants must be Keep All, or the drawer has no shaders in builds");
        }

        [Test]
        public void ResourcesShaders_BorrowNoPassFromUrp()
        {
            // A player build strips URP's own passes; a shader that borrows one is then unsupported and draws magenta.
            foreach (string path in Directory.GetFiles("Assets/Resources", "*.shader", SearchOption.AllDirectories))
            {
                Assert.IsFalse(Regex.IsMatch(File.ReadAllText(path), @"^\s*UsePass\s", RegexOptions.Multiline), $"{path}: write the pass out instead of UsePass");
            }
        }

        [TestCase("STDefault")]
        [TestCase("StationFloorTile")]
        [TestCase("StationUnlit")]
        [TestCase("StationScreen")]
        [TestCase("STTransparent")]
        [TestCase("StationGlass")]
        public void StationShader_HasADotsVariantInEveryPass(string name)
        {
            string source = File.ReadAllText(ShaderFolder + name + ".shader");
            int passes = Regex.Matches(source, @"^\s*Pass\s*$", RegexOptions.Multiline).Count;
            int includes = Regex.Matches(source, Regex.Escape(DotsInclude)).Count;
            Assert.Greater(passes, 0, name);
            Assert.AreEqual(passes, includes, $"{name}: every pass includes URP's DOTS.hlsl, or the drawer skips its renderers");
        }
    }
}
