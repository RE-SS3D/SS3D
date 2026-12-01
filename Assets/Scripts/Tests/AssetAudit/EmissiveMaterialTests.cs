using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AssetAudit
{
    /// <summary>
    /// URP's material validation (the inspector, a reimport) turns _EMISSION off on a Lit material whose GI flags
    /// carry no emissive bit, so a glow that looks right when made goes dark later. The cargo crates' lock lights
    /// were made with None and lost their glow (2026-12).
    /// </summary>
    public class EmissiveMaterialTests
    {
        [Test]
        public void GlowingLitMaterialsKeepAnEmissiveGiFlag()
        {
            List<string> dark = new();
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Art", "Assets/Content" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null || material.shader == null || material.shader.name != "Universal Render Pipeline/Lit"
                    || !material.IsKeywordEnabled("_EMISSION"))
                {
                    continue;
                }

                if ((material.globalIlluminationFlags & MaterialGlobalIlluminationFlags.AnyEmissive) == 0)
                {
                    dark.Add(path);
                }
            }

            Assert.IsEmpty(dark, "Set Global Illumination to Realtime (or Baked) so URP keeps the glow: " + string.Join(", ", dark));
        }
    }
}
