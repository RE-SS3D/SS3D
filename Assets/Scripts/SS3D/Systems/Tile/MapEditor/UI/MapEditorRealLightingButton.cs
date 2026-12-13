using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The Real Lighting toggle beside the Atmos and Power views (owner, 2026-12-13: a button on the panel, not a
    /// setting): on, the authoring fullbright is off and placed lights show what they reach
    /// (<see cref="MapEditorLighting.SetRealLighting"/>). Its own class because <see cref="MapEditorView"/> is over the
    /// size cap.
    /// </summary>
    internal static class MapEditorRealLightingButton
    {
        public const string Name = "systems-view-real-lighting";
        private const string ActiveClass = "map-editor-icon-btn--active";

        /// <summary>Wires a bare icon button and returns it with its hint.</summary>
        public static VisualElement Wire(Button button)
        {
            button.name = Name;
            button.clicked += () =>
            {
                MapEditorLighting.SetRealLighting(!MapEditorLighting.RealLighting);
                Show(button);
            };
            // The switch outlives a panel rebuild; the button reads it again whenever it is shown.
            button.RegisterCallback<AttachToPanelEvent>(_ => Show(button));
            Show(button);
            return MapEditorChrome.WithHint(button, "Real lighting", MapEditorPopoverSide.Right);
        }

        private static void Show(Button button) => button.EnableInClassList(ActiveClass, MapEditorLighting.RealLighting);
    }
}
