using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace EditorTests
{
    /// <summary>
    /// Glass draws with <c>SS3D/Station Glass</c>: a pass that filters what is behind it, then one that draws the
    /// surface over it. The ghost shares the glass palette and draws with its own <c>SS3D/Ghost</c>.
    /// </summary>
    public sealed class StationGlassTests
    {
        private const string Materials = "Assets/Content/WorldObjects/World/Materials/";
        private const string GlassShaderName = "SS3D/Station Glass";

        [TestCase("PaletteGlass")]
        [TestCase("PaletteGlassDoorway")]
        public void GlassMaterial_UsesStationGlass(string materialName)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>($"{Materials}{materialName}.mat");

            Assert.That(material, Is.Not.Null, materialName);
            Assert.That(material.shader.name, Is.EqualTo(GlassShaderName), materialName);
        }

        [Test]
        public void GhostMaterial_UsesGhostShader_ThatCompilesAndReadsTheTrail()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>($"{Materials}PaletteGhost.mat");

            Assert.That(material, Is.Not.Null);
            Assert.That(material.shader.name, Is.EqualTo("SS3D/Ghost"));
            Assert.That(material.shader.isSupported, Is.True);
            Assert.That(ShaderUtil.GetShaderMessageCount(material.shader), Is.Zero);

            // GhostSway only instances materials that read the trail; without these the ghost would not wobble.
            Assert.That(material.HasProperty("_GhostLag"), Is.True);
            Assert.That(material.HasProperty("_GhostOrigin"), Is.True);
        }

        [Test]
        public void StationGlass_CompilesAndFiltersBehindBeforeDrawingTheSurface()
        {
            Shader shader = Shader.Find(GlassShaderName);

            Assert.That(shader, Is.Not.Null);
            Assert.That(shader.isSupported, Is.True);
            Assert.That(ShaderUtil.GetShaderMessageCount(shader), Is.Zero);

            // The multiply must land first, or the surface's glints would be tinted by it.
            // Compare tag ids, as URP does: tag names are interned, so .name returns whichever spelling
            // registered first (seen as "SRPDEFAULTUNLIT").
            ShaderTagId lightMode = new("LightMode");
            Assert.That(shader.FindPassTagValue(0, lightMode), Is.EqualTo(new ShaderTagId("SRPDefaultUnlit")));
            Assert.That(shader.FindPassTagValue(1, lightMode), Is.EqualTo(new ShaderTagId("UniversalForward")));
        }

        [Test]
        public void StationGlass_CornerLinesAreOffUntilAMaterialAsksForThem()
        {
            Shader shader = Shader.Find(GlassShaderName);

            // The lines come from a geometry stage that treats every non-longest triangle edge as a border, so
            // they suit faceted hulls (the sleeper lid) and show spurious diagonals on fan-triangulated faces.
            int property = shader.FindPropertyIndex("_EdgeLine");
            Assert.That(property, Is.GreaterThanOrEqualTo(0));
            Assert.That(shader.GetPropertyDefaultFloatValue(property), Is.Zero);
        }
    }
}
