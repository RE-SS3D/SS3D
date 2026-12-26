using NUnit.Framework;
using SS3D.Systems.Comms.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace EditorTests
{
    public class CommsFeedBannerLayoutTests
    {
        private const string StyleSheetPath = "Assets/Content/Systems/UI/Comms/Feed/CommsFeed.uss";
        private const string PanelSettingsPath =
            "Assets/Content/Systems/UI/Interactions/RadialInteractionMenu/HudOverlayPanelSettings.asset";

        // Guards: the banner's layout settles at any window size. Placed by its own measured width, it flipped a pixel
        // forever at some (1920x888 at the HUD's 0.8667 scale), an error on every layout pass; a logged error fails the test.
        // Not cheaper because: the loop is in UI Toolkit's pixel rounding, which only a laid-out panel does.
        [Test]
        public void Banner_LayoutSettles_CentredAndClearOfTheOocColumn(
            [Values(1100, 1400, 1918, 1919, 1920, 1922, 2560)] int screenWidth)
        {
            PanelSettings settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath));
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = 0.8666667f;
            RenderTexture target = new(screenWidth, 888, 24);
            settings.targetTexture = target;
            GameObject host = new("CommsFeedBannerLayoutTests") { hideFlags = HideFlags.HideAndDontSave };
            CommsFeedView view = new(AssetDatabase.LoadAssetAtPath<StyleSheet>(StyleSheetPath));
            try
            {
                UIDocument document = host.AddComponent<UIDocument>();
                document.panelSettings = settings;
                VisualElement root = document.rootVisualElement;
                root.StretchToParentSize();
                view.Attach(root);
                view.ShowAnnouncement(null, "Welcome to the station crew, enjoy your stay.");

                // A pick lays the panel out first.
                root.panel.Pick(Vector2.zero);

                Rect banner = root.Q(className: "comms-feed__announce").worldBound;
                float width = root.panel.visualTree.layout.width;
                float centred = (width - banner.width) * 0.5f;
                float clearOfColumn = width - 488f - banner.width;
                Assert.That(banner.width, Is.InRange(639f, 1001f));
                Assert.That(banner.x, Is.EqualTo(Mathf.Max(16f, Mathf.Min(centred, clearOfColumn))).Within(1.5f));
            }
            finally
            {
                view.Detach();
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(settings);
                target.Release();
                Object.DestroyImmediate(target);
            }
        }
    }
}
