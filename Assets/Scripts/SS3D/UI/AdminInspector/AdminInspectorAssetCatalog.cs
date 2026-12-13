using SS3D.UI.Shell.Catalog;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.AdminInspector
{
    /// <summary>The admin inspector's stylesheets: its own USS over the shared <c>ui-tokens.uss</c> and <c>ui-controls.uss</c>.</summary>
    public sealed class AdminInspectorAssetCatalog : UiAssetCatalogBase
    {
        [SerializeField] private StyleSheet _uiTokens;
        [SerializeField] private StyleSheet _uiControls;
        [SerializeField] private StyleSheet _style;

        public StyleSheet UiTokens => _uiTokens;

        public StyleSheet UiControls => _uiControls;

        public StyleSheet Style => _style;

        protected override bool HasSurfaceAssets(out string missingField)
        {
            missingField = null;
            if (_uiTokens == null)
            {
                missingField = nameof(_uiTokens);
            }
            else if (_uiControls == null)
            {
                missingField = nameof(_uiControls);
            }
            else if (_style == null)
            {
                missingField = nameof(_style);
            }

            return missingField == null;
        }

#if UNITY_EDITOR
        public void EditorAssign(PanelSettings settings, StyleSheet tokens, StyleSheet typography, StyleSheet uiTokens,
            StyleSheet uiControls, StyleSheet style)
        {
            EditorAssignShared(settings, tokens, typography);
            _uiTokens = uiTokens;
            _uiControls = uiControls;
            _style = style;
        }
#endif
    }
}
