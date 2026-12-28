#if UNITY_EDITOR
using System.Collections.Generic;
using SS3D.UI.Shell.Catalog;
using SS3D.UI.Shell.RoundEnd;
using UnityEngine.UIElements;

namespace SS3D.Editor
{
    public static class RoundEndAssetCatalogBuilder
    {
        public static bool TryRebuildCatalog(out string error)
        {
            List<string> missing = new();
            PanelSettings settings = UiCatalogBuilderKit.LoadRequired<PanelSettings>(UiShellAssetPaths.PanelSettings, missing);
            StyleSheet tokens = UiCatalogBuilderKit.LoadRequired<StyleSheet>(UiShellAssetPaths.Ss3dTokens, missing);
            StyleSheet typography = UiCatalogBuilderKit.LoadRequired<StyleSheet>(UiShellAssetPaths.Ss3dTypography, missing);
            StyleSheet style = UiCatalogBuilderKit.LoadRequired<StyleSheet>(RoundEndAssetPaths.Style, missing);
            RoundEndAssetCatalog catalog = UiCatalogBuilderKit.LoadOrCreateCatalogAsset<RoundEndAssetCatalog>(RoundEndAssetPaths.Catalog);
            catalog.EditorAssign(settings, tokens, typography, style);
            return UiCatalogBuilderKit.FinalizeSave(missing, "Round-end summary visuals", catalog, out error);
        }
    }
}
#endif
