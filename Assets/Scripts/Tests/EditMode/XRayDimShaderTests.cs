using NUnit.Framework;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The map editor's x-ray (<c>TileLayerVisibilityService</c>) draws every dimmed piece with one material. Door lights and
    /// panel indicators tint their renderer through a property block of <c>_BaseColor</c> or <c>_Color</c> (black when idle
    /// or off); on the stock Unlit shader that overrode the dim colour and drew those pieces solid black.
    /// </summary>
    public sealed class XRayDimShaderTests
    {
        // Guards: the x-ray's tint can't be set by a property block meant for a door's light or a panel's indicators · Not cheaper because: the black pieces only show in a rendered frame
        [Test]
        public void XRayShader_HasNoColourTheLightsAndIndicatorsSet()
        {
            Shader shader = Resources.Load<Shader>("MapEditor/XRayDim");
            Assert.IsNotNull(shader, "Resources/MapEditor/XRayDim.shader is what the x-ray draws with");

            Material material = new(shader);
            try
            {
                Assert.IsTrue(material.HasProperty("_XRayDim"), "the x-ray tint");
                foreach (string property in new[] { "_BaseColor", "_Color", "_EmissionColor", "_BaseMap", "_MainTex" })
                    Assert.IsFalse(material.HasProperty(property), $"{property} is written per renderer by door lights, indicators and the power visual");
            }
            finally
            {
                Object.DestroyImmediate(material);
            }
        }
    }
}
