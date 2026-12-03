using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// Stops UI Toolkit's keyboard focus navigation inside the map editor. The Input Manager's Horizontal and Vertical
    /// axes include WASD, and UITK turns them into <see cref="NavigationMoveEvent"/>s. While a palette slot or button
    /// held focus, moving the camera walked focus across the editor's controls until it reached the search field, which
    /// then took the keys as text and stopped the camera. Directional moves are dropped whenever focus is in the editor
    /// or nowhere; Tab still moves between text fields.
    /// </summary>
    public sealed class MapEditorNavigationGuard
    {
        private readonly VisualElement _editorRoot;
        private VisualElement _panelRoot;

        public MapEditorNavigationGuard(VisualElement editorRoot)
        {
            _editorRoot = editorRoot;
            _editorRoot.RegisterCallback<AttachToPanelEvent>(_ => Attach());
            _editorRoot.RegisterCallback<DetachFromPanelEvent>(_ => Detach());
            if (_editorRoot.panel != null)
                Attach();
        }

        /// <summary>
        /// Whether a navigation move should be dropped. <paramref name="focused"/> is the panel's focused element, or
        /// null. Focus held by another UI on the same panel is left alone.
        /// </summary>
        public static bool ShouldBlock(NavigationMoveEvent.Direction direction, Focusable focused, VisualElement editorRoot)
        {
            VisualElement element = focused as VisualElement;
            if (element != null && editorRoot != null && element != editorRoot && !editorRoot.Contains(element))
                return false;

            bool tab = direction is NavigationMoveEvent.Direction.Next or NavigationMoveEvent.Direction.Previous;
            if (!tab)
                return true;

            // Tab between the editor's text fields (save name, room form) still works; from anything else it would
            // drop into the search field just as WASD did.
            return element?.GetFirstOfType<TextInputBaseField<string>>() == null;
        }

        private void Attach()
        {
            VisualElement panelRoot = _editorRoot.panel?.visualTree;
            if (panelRoot == _panelRoot)
                return;

            Detach();
            _panelRoot = panelRoot;
            // On the panel's root, not the editor's: with nothing focused UITK targets the panel root, which the
            // editor's own subtree never sees.
            _panelRoot?.RegisterCallback<NavigationMoveEvent>(OnNavigationMove, TrickleDown.TrickleDown);
        }

        private void Detach()
        {
            _panelRoot?.UnregisterCallback<NavigationMoveEvent>(OnNavigationMove, TrickleDown.TrickleDown);
            _panelRoot = null;
        }

        private void OnNavigationMove(NavigationMoveEvent evt)
        {
            FocusController focusController = _editorRoot.focusController;
            if (!ShouldBlock(evt.direction, focusController?.focusedElement, _editorRoot))
                return;

            evt.StopImmediatePropagation();
            focusController?.IgnoreEvent(evt);
        }
    }
}
