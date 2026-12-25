using System;
using System.Collections.Generic;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.Shell.Hud;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// One on-demand storage panel (Documents/design/inventory-storage.md §6; the look is the UI bible's
    /// <c>#gameplay/storage</c>): the container's grid on the specimen's see-through fill and darker edge, hugging the grid,
    /// and a tether to the slot it was opened from. In compact mode (HudSettings, off by default) it is the grid alone,
    /// and the slot's open button closes it; off, a 22 px line on top carries the container's icon, name, weight in numbers
    /// and ×. StoragePanelHost owns one of these per open container, places
    /// it (<see cref="StoragePanelLayout"/>) and can show several side by side.
    /// <para>
    /// The panel drags by its header, its rim or an empty cell (a cell with an item drags the item) with UITK pointer
    /// capture, like <c>MachineWindow</c>; the host's <c>InputInterface.RegisterDocument</c> keeps those pointer hits from
    /// leaking into world clicks. A dragged panel stays where it is put (<see cref="Moved"/>), and its tether keeps its point
    /// on the slot and stretches.
    /// </para>
    /// <para>
    /// A panel that lands on a static HUD element (the equipment, vitals, ability bar, OOC tab) or on another panel is
    /// moved up off it by <see cref="HudLayout"/>, as a translate over its own place. A later panel yields to an earlier
    /// one, and every panel to the one last dragged, which itself holds still under the pointer.
    /// </para>
    /// </summary>
    public sealed class StoragePanelView : VisualElement, IContainerPanel
    {
        /// <summary>
        /// A cell: the specimen's, at 48 px so an item keeps its 42 px; only the room around it goes. The panel has no set
        /// width: it hugs its grid, or its header when that is wider (StoragePanel.uss).
        /// </summary>
        public const float SlotSizePx = 48f;

        /// <summary>Fired when the player clicks this panel's close button (needs a server close request).</summary>
        public event Action CloseRequested;

        /// <summary>Fired when a drag gesture starts on one of this panel's slots. Position is panel-space.</summary>
        public event Action<StoragePanelView, StorageSlot, Vector2> SlotDragStarted;

        /// <summary>Fired as the pointer moves during a drag that started on this panel. Position is panel-space.</summary>
        public event Action<Vector2> SlotDragMoved;

        /// <summary>
        /// Fired when a drag gesture ends. Because pointer capture keeps events on the source slot,
        /// the source slot is passed alongside the release position — the actual drop target still
        /// needs to be resolved by hit-testing that position (see StoragePanelHost).
        /// </summary>
        public event Action<StoragePanelView, StorageSlot, Vector2> SlotDragEnded;

        /// <summary>
        /// Fired on a left click of a slot, bound or empty. The host takes the item into the active hand or stores the
        /// held item, in the slot or inside a container item there (Documents/design/inventory-storage.md §6, §7).
        /// </summary>
        public event Action<StoragePanelView, StorageSlot> SlotClicked;

        /// <summary>The corner open button of a slot holding a container item was clicked: open or close it nested.</summary>
        public event Action<StoragePanelView, StorageSlot> SlotOpenRequested;

        /// <summary>Right press on a bound slot: show the item's interactions.</summary>
        public event Action<StoragePanelView, StorageSlot> SlotContextRequested;

        private const string CompactClass = "storage-panel--compact";
        private const string UnanchoredClass = "storage-panel--unanchored";

        private readonly VisualElement _icon;
        private readonly Label _titleLabel;
        private readonly Label _weightLabel;
        private readonly Label _capacityLabel;
        private readonly VisualElement _slotGrid;
        private readonly StoragePanelTether _tether;
        private readonly List<StorageSlot> _slots = new();
        private readonly Sprite _openStorageIcon;
        private readonly HudMover _hudMover;

        private Vector2 _pushOffset;
        private VisualElement _anchor;
        private bool _isDragging;
        private bool _dragMoved;
        private int _dragPointerId = PointerId.invalidPointerId;
        private Vector2 _dragStartPointer;
        private Vector2? _worldPoint;
        private Vector2 _dragStartPosition;
        private string _iconClass;

        public AttachedContainer Container { get; private set; }

        /// <summary>Whether the open key is down, for the slots (<see cref="InventorySlot.OpenKeyHeld"/>).</summary>
        public Func<bool> OpenKeyHeld { get; set; }

        /// <summary>
        /// The slot this panel was opened from (a HUD well or a cell of another panel), which the tether points at. Null
        /// when there is none on screen (a locker), and once that slot leaves the screen: it points at the container then.
        /// </summary>
        public VisualElement Anchor
        {
            get => _anchor;
            set
            {
                _anchor = value;
                EnableInClassList(UnanchoredClass, _anchor == null);
            }
        }

        /// <summary>The player dragged the panel: it stays where it was put and is never placed again.</summary>
        public bool Moved { get; private set; }

        /// <summary>The host has placed the panel once, so other panels keep clear of it.</summary>
        internal bool Placed { get; set; }

        /// <summary>The size it was last placed at; zero until then.</summary>
        internal Vector2 PlacedSize { get; set; }

        /// <summary>The slot's bound when the tether was last pointed at it.</summary>
        internal Rect TetheredTo { get; private set; }

        /// <summary>What the tether points at while there is no slot; made by the layout.</summary>
        internal StoragePanelWorldTip WorldTip { get; set; }

        /// <summary>The grid alone, the whole header gone (HudSettings' Compact storage panels, off by default).</summary>
        public bool Compact
        {
            get => ClassListContains(CompactClass);
            set
            {
                if (value != Compact)
                {
                    EnableInClassList(CompactClass, value);
                }
            }
        }

        public StoragePanelView(Sprite openStorageIcon = null)
        {
            _openStorageIcon = openStorageIcon;
            AddToClassList("storage-panel");

            VisualElement header = new();
            header.AddToClassList("storage-panel__header");

            _icon = new VisualElement { pickingMode = PickingMode.Ignore };
            _icon.AddToClassList("storage-panel__icon");

            _titleLabel = new Label { pickingMode = PickingMode.Ignore };
            _titleLabel.AddToClassList("storage-panel__title");

            VisualElement weight = new() { pickingMode = PickingMode.Ignore };
            weight.AddToClassList("storage-panel__weight");
            _weightLabel = new Label { pickingMode = PickingMode.Ignore };
            _weightLabel.AddToClassList("storage-panel__weight-value");
            _capacityLabel = new Label { pickingMode = PickingMode.Ignore };
            _capacityLabel.AddToClassList("storage-panel__weight-capacity");
            weight.Add(_weightLabel);
            weight.Add(_capacityLabel);

            Button closeButton = new(() => CloseRequested?.Invoke()) { text = "×" };
            closeButton.AddToClassList("storage-panel__close");
            closeButton.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());

            header.Add(_icon);
            header.Add(_titleLabel);
            header.Add(weight);
            header.Add(closeButton);

            _slotGrid = new VisualElement();
            _slotGrid.AddToClassList("storage-panel__grid");

            // The tether reaches down to the slot, so it isn't part of what the HUD push keeps clear of the HUD.
            _tether = new StoragePanelTether();
            _tether.AddToClassList(HudFrame.FootprintIgnoreClass);

            Add(header);
            Add(_slotGrid);
            Add(_tether);

            _hudMover = new HudMover(this, HudElement.StoragePanels, HudPush.Up);
            _hudMover.Moved += offset =>
            {
                _pushOffset = offset;
                RefreshTether();
            };

            // Slots and the close button keep their left presses, so what reaches the panel is its header or its rim.
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(evt =>
            {
                if (evt.target == this)
                {
                    EndDrag();
                }
            });
        }

        /// <summary>
        /// A preview's panel with no container (the HUD preview window): <paramref name="title"/> over a grid of
        /// <paramref name="size"/> cells, the first ones showing <paramref name="icons"/>.
        /// </summary>
        public void ShowSample(string title, Vector2Int size, IReadOnlyList<Sprite> icons)
        {
            _titleLabel.text = title;
            SetIcon(IconClass(title));
            ShowWeight(4.2f, 20f);
            RebuildGrid(size);
            for (int i = 0; i < _slots.Count; i++)
            {
                Sprite icon = icons != null && i < icons.Count ? icons[i] : null;
                _slots[i].Bind(null);
                _slots[i].ItemIcon = icon;
                _slots[i].EnableInClassList("storage-slot--empty", icon == null);
                _slots[i].EnableInClassList("inventory-slot--filled", icon != null);
            }
        }

        public void Bind(AttachedContainer container)
        {
            Container = container;
            _titleLabel.text = container.ContainerName;
            SetIcon(IconClass(container.ContainerName));

            RebuildGrid(new Vector2Int(Mathf.Max(0, container.Size.x), Mathf.Max(0, container.Size.y)));
            RefreshContents();

            container.OnContentsChanged += HandleContentsChanged;
        }

        public void Unbind()
        {
            if (Container != null)
            {
                Container.OnContentsChanged -= HandleContentsChanged;
            }
        }

        /// <summary>
        /// The header's glyph, by the container's name as the UI bible's storage card picks it: a belt (a toolbelt too), a
        /// backpack, a toolbox's wrench, else a box. StoragePanel.uss gives each class its icon.
        /// </summary>
        public static string IconClass(string containerName)
        {
            string name = containerName ?? string.Empty;
            if (name.IndexOf("belt", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "storage-panel__icon--belt";
            }

            if (name.IndexOf("pack", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "storage-panel__icon--backpack";
            }

            return name.IndexOf("tool", StringComparison.OrdinalIgnoreCase) >= 0 ? "storage-panel__icon--wrench" : "storage-panel__icon--box";
        }

        /// <summary>Finds the slot (if any) whose world bound contains the given panel-space position.</summary>
        public StorageSlot HitTestSlot(Vector2 panelPosition)
        {
            foreach (StorageSlot slot in _slots)
            {
                if (slot.worldBound.Contains(panelPosition))
                {
                    return slot;
                }
            }

            return null;
        }

        /// <summary>
        /// Points the tether at the slot again, after the panel or the slot moved. Hidden while the slot is hidden or the
        /// point is on the panel. With no slot, or once it has left the screen, it points at the container in the world.
        /// </summary>
        public void RefreshTether()
        {
            if (Anchor?.panel == null)
            {
                Anchor = null;
                PointTether(_worldPoint);
                return;
            }

            Rect slot = Anchor.worldBound;
            Rect box = worldBound;
            TetheredTo = slot;
            if (!(slot.width > 0f) || !(box.width > 0f))
            {
                _tether.Hide();
                return;
            }

            // In the panel's own units: its parent may be scaled (HudSettings), and the tether is drawn inside the panel. Through
            // the parent, less the HUD push just set, since the panel's own transform catches up only at the next layout.
            VisualElement space = parent ?? this;
            Vector2 slotTop = space.WorldToLocal(new Vector2(slot.center.x, slot.yMin));
            PointTether(new Vector2(slotTop.x, slotTop.y + StoragePanelPlacement.TetherReachPx));
        }

        /// <summary>Points the tether at a spot in the world, given in the parent's space; null for none. Only while there is no slot.</summary>
        internal void PointAtWorld(Vector2? point)
        {
            if (point == _worldPoint)
            {
                return;
            }

            _worldPoint = point;
            RefreshTether();
        }

        /// <param name="point">In the parent's space.</param>
        private void PointTether(Vector2? point)
        {
            if (point == null || !(layout.width > 0f))
            {
                _tether.Hide();
                return;
            }

            Vector2 local = point.Value - layout.position - _pushOffset;
            _tether.PointAt(layout.size, local, new Vector2(resolvedStyle.borderLeftWidth, resolvedStyle.borderTopWidth));
        }

        private void SetIcon(string iconClass)
        {
            if (_iconClass != null)
            {
                _icon.RemoveFromClassList(_iconClass);
            }

            _iconClass = iconClass;
            _icon.AddToClassList(iconClass);
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != (int)MouseButton.LeftMouse)
            {
                return;
            }

            BeginDrag(evt.pointerId, evt.position);
            evt.StopPropagation();
        }

        /// <summary>A press on the header, the rim or an empty cell: the panel follows the pointer once it has moved.</summary>
        private void BeginDrag(int pointerId, Vector2 pressPosition)
        {
            BringToFront();
            _isDragging = true;
            _dragMoved = false;
            _hudMover.Held = true;
            _dragPointerId = pointerId;
            _dragStartPointer = pressPosition;
            _dragStartPosition = new Vector2(resolvedStyle.left, resolvedStyle.top);
            this.CapturePointer(pointerId);
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (!_isDragging || evt.pointerId != _dragPointerId)
            {
                return;
            }

            // A press that barely moves is not a drag: the panel would leave its place for a twitch.
            if (!Moved && ((Vector2)evt.position - _dragStartPointer).magnitude < StorageSlot.DragThresholdPx)
            {
                return;
            }

            if (!_dragMoved)
            {
                // The push becomes part of the panel's own place, so it doesn't jump on release, and the others yield to it.
                _dragMoved = true;
                _dragStartPosition += _hudMover.Settle();
                _hudMover.Prioritize();
            }

            // The move in the parent's units, which a HudSettings scale makes differ from screen pixels.
            Vector2 delta = parent != null
                ? parent.WorldToLocal(evt.position) - parent.WorldToLocal(_dragStartPointer)
                : (Vector2)evt.position - _dragStartPointer;
            Vector2 newPosition = _dragStartPosition + delta;
            ClampToParent(ref newPosition);
            style.left = newPosition.x;
            style.top = newPosition.y;
            Moved = true;
            evt.StopPropagation();
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (!_isDragging || evt.pointerId != _dragPointerId)
            {
                return;
            }

            EndDrag();
            evt.StopPropagation();
        }

        private void EndDrag()
        {
            if (!_isDragging)
            {
                return;
            }

            _isDragging = false;
            _hudMover.Held = false;
            if (this.HasPointerCapture(_dragPointerId))
            {
                this.ReleasePointer(_dragPointerId);
            }

            _dragPointerId = PointerId.invalidPointerId;
        }

        private void ClampToParent(ref Vector2 position)
        {
            VisualElement parentElement = parent;
            if (parentElement == null)
            {
                return;
            }

            float panelWidth = resolvedStyle.width;
            float panelHeight = resolvedStyle.height;
            if (float.IsNaN(panelWidth) || float.IsNaN(panelHeight))
            {
                return;
            }

            position.x = Mathf.Clamp(position.x, 0f, Mathf.Max(0f, parentElement.resolvedStyle.width - panelWidth));
            position.y = Mathf.Clamp(position.y, 0f, Mathf.Max(0f, parentElement.resolvedStyle.height - panelHeight));
        }

        private void HandleContentsChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            RefreshContents();
        }

        private void RebuildGrid(Vector2Int size)
        {
            _slotGrid.Clear();
            _slots.Clear();

            for (int y = 0; y < size.y; y++)
            {
                VisualElement row = new();
                row.AddToClassList("storage-panel__grid-row");

                for (int x = 0; x < size.x; x++)
                {
                    StorageSlot slot = new() { OpenButtonIcon = _openStorageIcon, OpenKeyHeld = () => OpenKeyHeld != null && OpenKeyHeld() };
                    SlotExamineHover.Wire(slot, () => slot.BoundItem);
                    slot.DragStarted += (s, pos) => SlotDragStarted?.Invoke(this, s, pos);
                    slot.DragMoved += (_, pos) => SlotDragMoved?.Invoke(pos);
                    slot.DragEnded += (s, pos) => SlotDragEnded?.Invoke(this, s, pos);
                    slot.Clicked += s => SlotClicked?.Invoke(this, s);
                    slot.PanelDragRequested += BeginDrag;
                    slot.OpenRequested += () => SlotOpenRequested?.Invoke(this, slot);
                    slot.ContextRequested += _ =>
                    {
                        if (slot.BoundItem != null)
                        {
                            SlotContextRequested?.Invoke(this, slot);
                        }
                    };
                    _slots.Add(slot);
                    row.Add(slot);
                }

                _slotGrid.Add(row);
            }
        }

        /// <summary>The panel's cells, in rows.</summary>
        internal IReadOnlyList<StorageSlot> Slots => _slots;

        /// <summary>Dims the slots whose item waits for the hand to move it.</summary>
        public void RefreshPending(PendingTransfers pending)
        {
            foreach (StorageSlot slot in _slots)
            {
                slot.Pending = slot.BoundItem != null && pending != null && pending.IsPending(slot.BoundItem);
            }
        }

        /// <summary>Stack counts change without a contents event (merge, spend); see <see cref="StorageSlot.RefreshStackCount"/>.</summary>
        public void RefreshStackCounts()
        {
            foreach (StorageSlot slot in _slots)
            {
                slot.RefreshStackCount();
            }
        }

        /// <summary>Marks each container item's open button while its own panel is open.</summary>
        public void RefreshOpenButtons(Func<AttachedContainer, bool> isOpen)
        {
            foreach (StorageSlot slot in _slots)
            {
                slot.OpenButtonActive = ItemStorage.TryGetStorageOn(slot.BoundItem, out AttachedContainer storage) && isOpen(storage);
            }
        }

        private void RefreshContents()
        {
            if (Container == null)
            {
                return;
            }

            for (int y = 0; y < Container.Size.y; y++)
            {
                for (int x = 0; x < Container.Size.x; x++)
                {
                    int index = (y * Container.Size.x) + x;
                    if (index >= _slots.Count)
                    {
                        continue;
                    }

                    Vector2Int position = new(x, y);
                    Item item = Container.ItemAt(position);
                    _slots[index].Position = position;
                    _slots[index].Bind(item);
                }
            }

            ShowWeight(Container.Weight, Mathf.Max(0.01f, Container.MaxWeight));
        }

        private void ShowWeight(float weight, float capacity)
        {
            _weightLabel.text = $"{weight:0.0}";
            _capacityLabel.text = $"/{capacity:0.#} KG";

            float pct = Mathf.Clamp01(weight / capacity);
            bool warning = pct >= 0.7f && pct < 0.9f;
            bool danger = pct >= 0.9f;
            _weightLabel.EnableInClassList("storage-panel__weight-value--warning", warning);
            _weightLabel.EnableInClassList("storage-panel__weight-value--danger", danger);
        }

        /// <summary>
        /// Local visual teardown only, per IContainerPanel — called when the container's own open
        /// state changes server-side. StoragePanelHost.RequestClose is the player-initiated path.
        /// </summary>
        void IContainerPanel.Close()
        {
            EndDrag();
            Unbind();
            RemoveFromHierarchy();
        }
    }
}
