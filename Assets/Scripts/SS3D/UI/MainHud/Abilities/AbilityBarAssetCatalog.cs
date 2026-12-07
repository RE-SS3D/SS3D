using SS3D.UI.Shell.Catalog;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Abilities
{
    /// <summary>The ability bar's stylesheets: its own USS over the shared <c>ui-tokens.uss</c>.</summary>
    public sealed class AbilityBarAssetCatalog : UiAssetCatalogBase
    {
        [SerializeField] private StyleSheet _uiTokens;
        [SerializeField] private StyleSheet _style;

        public StyleSheet UiTokens => _uiTokens;

        public StyleSheet Style => _style;

        protected override bool HasSurfaceAssets(out string missingField)
        {
            missingField = _uiTokens == null ? nameof(_uiTokens) : _style == null ? nameof(_style) : null;
            return missingField == null;
        }

#if UNITY_EDITOR
        public void EditorAssign(PanelSettings settings, StyleSheet tokens, StyleSheet typography, StyleSheet uiTokens, StyleSheet style)
        {
            EditorAssignShared(settings, tokens, typography);
            _uiTokens = uiTokens;
            _style = style;
        }
#endif
    }
}
