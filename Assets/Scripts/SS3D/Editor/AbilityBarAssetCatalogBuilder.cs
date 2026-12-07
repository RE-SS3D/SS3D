#if UNITY_EDITOR
using System.Collections.Generic;
using SS3D.UI.MainHud.Abilities;
using SS3D.UI.Shell.Catalog;
using UnityEngine.UIElements;

namespace SS3D.Editor
{
    /// <summary>Builds the ability bar's catalog; part of the umbrella UI catalog rebuild.</summary>
    public static class AbilityBarAssetCatalogBuilder
    {
        public static bool TryRebuildCatalog(out string error)
        {
            List<string> missing = new();
            PanelSettings settings = UiCatalogBuilderKit.LoadRequired<PanelSettings>(UiShellAssetPaths.PanelSettings, missing);
            StyleSheet tokens = UiCatalogBuilderKit.LoadRequired<StyleSheet>(UiShellAssetPaths.Ss3dTokens, missing);
            StyleSheet typography = UiCatalogBuilderKit.LoadRequired<StyleSheet>(UiShellAssetPaths.Ss3dTypography, missing);
            StyleSheet uiTokens = UiCatalogBuilderKit.LoadRequired<StyleSheet>(AbilityBarAssetPaths.UiTokens, missing);
            StyleSheet style = UiCatalogBuilderKit.LoadRequired<StyleSheet>(AbilityBarAssetPaths.Style, missing);
            AbilityBarAssetCatalog catalog = UiCatalogBuilderKit.LoadOrCreateCatalogAsset<AbilityBarAssetCatalog>(AbilityBarAssetPaths.Catalog);
            catalog.EditorAssign(settings, tokens, typography, uiTokens, style);
            return UiCatalogBuilderKit.FinalizeSave(missing, "Ability bar", catalog, out error);
        }
    }
}
#endif
