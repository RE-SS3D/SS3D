using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// No panel follows the desktop's own scaling. The HUD's size is the player's UI Scale times the screen height's factor
    /// (<c>HudSettings.ScreenScaleFor</c>); constant physical size multiplies the desktop's scaling in as well, which on a 4K
    /// TV (Windows sets those to 300 %) drew the HUD three times too big, even at the smallest UI Scale (playtest, 2026-12-30).
    /// </summary>
    public sealed class PanelScaleAuditTests
    {
        [Test]
        public void Panels_IgnoreTheDesktopsScaling()
        {
            List<string> physical = new();
            string[] guids = AssetDatabase.FindAssets("t:PanelSettings", new[] { "Assets/Content" });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetDatabase.LoadAssetAtPath<PanelSettings>(path).scaleMode == PanelScaleMode.ConstantPhysicalSize)
                {
                    physical.Add(path);
                }
            }

            Assert.IsNotEmpty(guids, "No panels found");
            Assert.IsEmpty(physical, string.Join("\n", physical));
        }
    }
}
