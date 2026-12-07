#if UNITY_EDITOR
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// The baker's controls column for the focused item: its camera (<see cref="ItemIconCameraPanel"/>), the game's own
    /// icon in the HUD's slots, and the look and export settings (<see cref="ItemIconSettingsPanel"/>). The preview is
    /// the stage's (<see cref="ItemIconStage"/>).
    /// </summary>
    public sealed partial class ItemIconBakerWindow
    {
        private ScrollView _detail;
        private VisualElement _slotIcon;
        private VisualElement _cellIcon;

        private VisualElement BuildDetail()
        {
            VisualElement plate = ItemIconBakerUi.Element("icon-baker__detail");
            plate.AddToClassList("icon-baker__plate");
            _detail = new ScrollView(ScrollViewMode.Vertical);
            _detail.AddToClassList("icon-baker__detail-scroll");
            _detail.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            plate.Add(_detail);
            return plate;
        }

        /// <summary>
        /// Rebuilds the stage and the controls for the focused item and the current settings; with
        /// <paramref name="rerender"/>, also queues a new preview (not needed for a view-only change such as the backdrop).
        /// </summary>
        public void RefreshDetail(bool rerender)
        {
            if (_detail == null)
            {
                return;
            }

            float scroll = _detail.scrollOffset.y;
            _detail.Clear();
            _slotIcon = null;
            ItemIconEntry entry = Focused;
            Item item = Subject;
            _stage.Show(item != null ? entry : null);
            if (item == null)
            {
                return;
            }

            _camera.Build(_detail, item, _draft != null && _draft.Dirty);
            AddInGame();
            _settingsPanel.BuildLook(_detail);
            _settingsPanel.BuildExport(_detail, entry);
            _detail.schedule.Execute(() => _detail.scrollOffset = new Vector2(0f, scroll));
            if (rerender)
            {
                _stage.Queue();
            }
        }

        private void AddInGame()
        {
            _detail.Add(ItemIconBakerUi.Section("In game"));
            VisualElement row = ItemIconBakerUi.Element("icon-baker__in-game");
            _slotIcon = AddSlot(row, "HAND SLOT", false);
            _cellIcon = AddSlot(row, "STORAGE CELL", true);
            _detail.Add(row);
            _detail.Add(ItemIconBakerUi.Label(
                "The game's own 128 px icon (rotation, lens and framing from the prefab, no look), at the HUD's slot sizes.",
                "icon-baker__note"));
            RefreshInGame();
        }

        private static VisualElement AddSlot(VisualElement row, string caption, bool cell)
        {
            VisualElement item = ItemIconBakerUi.Element("icon-baker__in-game-item");
            VisualElement slot = ItemIconBakerUi.Element("icon-baker__slot");
            slot.EnableInClassList("icon-baker__slot--cell", cell);
            VisualElement icon = ItemIconBakerUi.Element("icon-baker__slot-icon");
            slot.Add(icon);
            item.Add(slot);
            item.Add(ItemIconBakerUi.Label(caption, "icon-baker__caption"));
            row.Add(item);
            return icon;
        }

        private void RefreshInGame()
        {
            if (_slotIcon == null || _state.FocusedPath == null)
            {
                return;
            }

            // The worn form has no game-size thumbnail: show the preview, scaled down like the game's.
            Texture2D texture = _stage.WornPreview ? _stage.Preview : _thumbnails.Get(_state.FocusedPath);
            StyleBackground background = texture != null ? new StyleBackground(texture) : new StyleBackground(StyleKeyword.Null);
            _slotIcon.style.backgroundImage = background;
            _cellIcon.style.backgroundImage = background;
        }
    }
}
#endif
