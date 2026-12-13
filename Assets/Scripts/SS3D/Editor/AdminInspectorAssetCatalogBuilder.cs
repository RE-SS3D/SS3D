#if UNITY_EDITOR
using System.Collections.Generic;
using SS3D.UI.AdminInspector;
using SS3D.UI.Shell.Catalog;
using UnityEngine.UIElements;

namespace SS3D.Editor
{
    /// <summary>Builds the admin inspector's catalog; part of the umbrella UI catalog rebuild.</summary>
    public static class AdminInspectorAssetCatalogBuilder
    {
        public static bool TryRebuildCatalog(out string error)
        {
            List<string> missing = new();
            PanelSettings settings = UiCatalogBuilderKit.LoadRequired<PanelSettings>(UiShellAssetPaths.PanelSettings, missing);
            StyleSheet tokens = UiCatalogBuilderKit.LoadRequired<StyleSheet>(UiShellAssetPaths.Ss3dTokens, missing);
            StyleSheet typography = UiCatalogBuilderKit.LoadRequired<StyleSheet>(UiShellAssetPaths.Ss3dTypography, missing);
            StyleSheet uiTokens = UiCatalogBuilderKit.LoadRequired<StyleSheet>(AdminInspectorAssetPaths.UiTokens, missing);
            StyleSheet uiControls = UiCatalogBuilderKit.LoadRequired<StyleSheet>(AdminInspectorAssetPaths.UiControls, missing);
            StyleSheet style = UiCatalogBuilderKit.LoadRequired<StyleSheet>(AdminInspectorAssetPaths.Style, missing);
            AdminInspectorAssetCatalog catalog =
                UiCatalogBuilderKit.LoadOrCreateCatalogAsset<AdminInspectorAssetCatalog>(AdminInspectorAssetPaths.Catalog);
            catalog.EditorAssign(settings, tokens, typography, uiTokens, uiControls, style);
            return UiCatalogBuilderKit.FinalizeSave(missing, "Admin inspector", catalog, out error);
        }
    }
}
#endif
