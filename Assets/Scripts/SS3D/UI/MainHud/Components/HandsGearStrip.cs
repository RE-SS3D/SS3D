using System;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// The two hand wells at the bottom centre, with belt, ID and back hanging off their left and the two pockets, side by
    /// side, off their right (the UI bible's hands strip, HandsGearStrip.uss): the hands alone make up the strip's layout,
    /// so its centre is theirs. Each hand is a wide 110 x 80 well with L or R in its inner top corner; the gear wells are
    /// 64 px. A pocket is a plain gear well holding one item, /tg/'s left and right pockets (owner, 2026-12-16).
    /// </summary>
    public class HandsGearStrip : VisualElement
    {
        private const float GearWellSize = 64f;
        private const float HandWellWidth = 110f;
        private const float HandWellHeight = 80f;

        public enum GearSlot
        {
            Belt,
            Id,
            PocketLeft,
            PocketRight,
            Back,
        }

        public enum HandSlot
        {
            Left,
            Right,
        }

        /// <summary>
        /// Fired when a hand well is clicked. Argument is true for the left (first) hand slot.
        /// </summary>
        public event Action<bool> HandClickRequested;

        /// <summary>
        /// Fired when a gear-strip slot (belt, ID, a pocket, back) is clicked: equips or unequips against the active hand
        /// (Documents/design/inventory-storage.md §6/§11).
        /// </summary>
        public event Action<GearSlot> GearSlotClicked;

        public event Action<GearSlot, Vector2> GearDragStarted;
        public event Action<GearSlot, Vector2> GearDragMoved;
        public event Action<GearSlot, Vector2> GearDragEnded;

        public event Action<HandSlot, Vector2> HandDragStarted;
        public event Action<HandSlot, Vector2> HandDragMoved;
        public event Action<HandSlot, Vector2> HandDragEnded;

        private readonly InventorySlot _belt;
        private readonly InventorySlot _id;
        private readonly InventorySlot _pocketLeft;
        private readonly InventorySlot _pocketRight;
        private readonly InventorySlot _back;
        private readonly InventorySlot _handLeft;
        private readonly InventorySlot _handRight;

        private GearSlot? _dragGear;
        private HandSlot? _dragHand;
        private bool _dragMoved;

        /// <summary>The two hand wells; readouts about what the hands hold (the disk pinpointer chip) hang above it.</summary>
        public VisualElement HandsGroup { get; }

        /// <summary>What hangs off the hands' right: the two pockets (the EVA switches moved by the equipment toggle, 2026-12-16).</summary>
        public VisualElement SideGroup { get; }

        public HandsGearStrip(MainHudIconSet icons)
        {
            AddToClassList("hands-gear-strip");

            _belt = CreateGearSlot(GearSlot.Belt, "Belt", icons.Belt, GearWellSize);
            _id = CreateGearSlot(GearSlot.Id, "ID", icons.Id, GearWellSize);
            _pocketLeft = CreateGearSlot(GearSlot.PocketLeft, "Left pocket", icons.Pocket, GearWellSize);
            _pocketRight = CreateGearSlot(GearSlot.PocketRight, "Right pocket", icons.Pocket, GearWellSize);
            // Frameless, the pocket glyph staying under the item (owner, 2026-12-16; HandsGearStrip.uss).
            foreach (InventorySlot pocket in new InventorySlot[] { _pocketLeft, _pocketRight })
            {
                pocket.AddToClassList("hands-gear-strip__slot--pocket");
                pocket.EmptyIconUnderItem = true;
            }
            _back = CreateGearSlot(GearSlot.Back, "Back", icons.Back, GearWellSize);

            VisualElement gear = new();
            gear.AddToClassList("hands-gear-strip__gear");
            gear.Add(_belt);
            gear.Add(_id);
            gear.Add(_back);

            // The pockets, side by side on the hands' right (owner, 2026-12-15 and 2026-12-16).
            SideGroup = new VisualElement();
            SideGroup.AddToClassList("hands-gear-strip__side");
            SideGroup.Add(_pocketLeft);
            SideGroup.Add(_pocketRight);

            _handLeft = CreateHandSlot(HandSlot.Left, "Left hand", icons.HandLeft);
            _handRight = CreateHandSlot(HandSlot.Right, "Right hand", icons.HandRight);

            HandsGroup = new VisualElement();
            HandsGroup.AddToClassList("hands-gear-strip__hands");
            HandsGroup.Add(_handLeft);
            HandsGroup.Add(_handRight);

            // The clip across the gap between the wells while both guns are aimed together (after the wells: drawn on them).
            VisualElement dualLink = new();
            dualLink.AddToClassList("hands-gear-strip__dual-link");
            dualLink.pickingMode = PickingMode.Ignore;
            HandsGroup.Add(dualLink);

            Add(gear);
            Add(HandsGroup);
            Add(SideGroup);

            SetActiveHand(leftIsActive: true);
        }

        public void SetGearIcon(GearSlot slot, Sprite itemIcon)
        {
            SetGearContents(slot, itemIcon, itemName: null);
        }

        /// <summary>
        /// Updates a gear well's icon and label. Empty <paramref name="itemName"/> restores the slot's own name.
        /// </summary>
        public void SetGearContents(GearSlot slot, Sprite itemIcon, string itemName)
        {
            InventorySlot inventorySlot = GetGearSlot(slot);
            if (inventorySlot == null)
            {
                return;
            }

            inventorySlot.ItemIcon = itemIcon;
            inventorySlot.SlotLabel = string.IsNullOrEmpty(itemName) ? DefaultGearLabel(slot) : itemName;
        }

        public InventorySlot GetGearInventorySlot(GearSlot slot) => GetGearSlot(slot);

        public InventorySlot GetHandInventorySlot(HandSlot slot) => slot == HandSlot.Left ? _handLeft : _handRight;

        public void SetHandIcons(Sprite leftItemIcon, Sprite rightItemIcon)
        {
            SetHandContents(HandSlot.Left, leftItemIcon, itemName: null);
            SetHandContents(HandSlot.Right, rightItemIcon, itemName: null);
        }

        public void SetHandContents(HandSlot slot, Sprite itemIcon, string itemName)
        {
            InventorySlot inventorySlot = GetHandInventorySlot(slot);
            inventorySlot.ItemIcon = itemIcon;
            if (inventorySlot.Reserved && itemIcon == null)
            {
                inventorySlot.SlotLabel = "Reserved";
            }
            else
            {
                inventorySlot.SlotLabel = string.IsNullOrEmpty(itemName)
                    ? (slot == HandSlot.Left ? "Left hand" : "Right hand")
                    : itemName;
            }
        }

        public void SetHandStackCount(HandSlot slot, int count) => GetHandInventorySlot(slot).StackCount = count;

        public void SetHandPending(HandSlot slot, bool pending) => GetHandInventorySlot(slot).Pending = pending;

        public void SetGearPending(GearSlot slot, bool pending)
        {
            InventorySlot inventorySlot = GetGearSlot(slot);
            if (inventorySlot != null)
            {
                inventorySlot.Pending = pending;
            }
        }

        public void SetGearStackCount(GearSlot slot, int count)
        {
            InventorySlot inventorySlot = GetGearSlot(slot);
            if (inventorySlot != null)
            {
                inventorySlot.StackCount = count;
            }
        }

        public void SetHandReserved(HandSlot slot, bool reserved)
        {
            InventorySlot inventorySlot = GetHandInventorySlot(slot);
            inventorySlot.Reserved = reserved;
            if (reserved && inventorySlot.ItemIcon == null)
            {
                inventorySlot.SlotLabel = "Reserved";
            }
            else if (!reserved && inventorySlot.ItemIcon == null)
            {
                inventorySlot.SlotLabel = slot == HandSlot.Left ? "Left hand" : "Right hand";
            }
        }

        public void SetActiveHand(bool leftIsActive)
        {
            _handLeft.EnableInClassList("inventory-slot--active-hand", leftIsActive);
            _handRight.EnableInClassList("inventory-slot--active-hand", !leftIsActive);
        }

        /// <summary>
        /// Both hands' guns are aimed together (<c>DualWieldRules.TryGet</c>): the wells are clipped together and the other
        /// hand's well is outlined too, dimmer than the selected one, so the dual wield shows when the guns are not raised.
        /// </summary>
        public void SetDualWield(bool dualWield) => HandsGroup.EnableInClassList("hands-gear-strip__hands--dual-wield", dualWield);

        private InventorySlot GetGearSlot(GearSlot slot) => slot switch
        {
            GearSlot.Belt => _belt,
            GearSlot.Id => _id,
            GearSlot.PocketLeft => _pocketLeft,
            GearSlot.PocketRight => _pocketRight,
            GearSlot.Back => _back,
            _ => null,
        };

        private static string DefaultGearLabel(GearSlot slot) => slot switch
        {
            GearSlot.Belt => "Belt",
            GearSlot.Id => "ID",
            GearSlot.PocketLeft => "Left pocket",
            GearSlot.PocketRight => "Right pocket",
            GearSlot.Back => "Back",
            _ => string.Empty,
        };

        private InventorySlot CreateGearSlot(GearSlot slot, string label, Sprite emptyIcon, float size)
        {
            InventorySlot inventorySlot = CreateSlot(label, emptyIcon, size);
            inventorySlot.AddToClassList("hands-gear-strip__slot--" + slot.ToString().ToLowerInvariant());
            inventorySlot.RegisterCallback<ClickEvent>(_ =>
            {
                if (_dragMoved)
                {
                    return;
                }

                GearSlotClicked?.Invoke(slot);
            });
            WireDrag(
                inventorySlot,
                () => inventorySlot.ItemIcon != null,
                () =>
                {
                    _dragGear = slot;
                    _dragHand = null;
                },
                pos => GearDragStarted?.Invoke(slot, pos),
                pos => GearDragMoved?.Invoke(slot, pos),
                pos => GearDragEnded?.Invoke(slot, pos));
            return inventorySlot;
        }

        private InventorySlot CreateHandSlot(HandSlot slot, string label, Sprite emptyIcon)
        {
            InventorySlot inventorySlot = CreateSlot(label, emptyIcon, HandWellHeight);
            bool left = slot == HandSlot.Left;
            inventorySlot.SetWellSize(HandWellWidth, HandWellHeight);
            inventorySlot.AddToClassList("inventory-slot--wide");
            inventorySlot.ShowHandMark(left);
            inventorySlot.RegisterCallback<ClickEvent>(_ =>
            {
                if (_dragMoved)
                {
                    return;
                }

                HandClickRequested?.Invoke(left);
            });
            WireDrag(
                inventorySlot,
                () => inventorySlot.ItemIcon != null,
                () =>
                {
                    _dragHand = slot;
                    _dragGear = null;
                },
                pos => HandDragStarted?.Invoke(slot, pos),
                pos => HandDragMoved?.Invoke(slot, pos),
                pos => HandDragEnded?.Invoke(slot, pos));
            return inventorySlot;
        }

        private void WireDrag(
            InventorySlot inventorySlot,
            Func<bool> canDrag,
            Action onBegin,
            Action<Vector2> started,
            Action<Vector2> moved,
            Action<Vector2> ended)
        {
            Vector2 dragOrigin = default;
            bool pressed = false;

            // Always clear the click-suppression flag on press — including empty wells. Otherwise a
            // prior drag leaves _dragMoved true and empty-hand clicks (which never re-enter the
            // canDrag path) permanently fail to select a hand.
            inventorySlot.RegisterCallback<PointerDownEvent>(evt =>
            {
                // Drags are left-button only. UI Toolkit sends a down and an up for each mouse button, so
                // another button pressed mid-drag must neither restart the drag nor (on its release) end it.
                if (evt.button != (int)MouseButton.LeftMouse)
                {
                    if (inventorySlot.HasPointerCapture(evt.pointerId))
                    {
                        evt.StopPropagation();
                    }

                    return;
                }

                _dragMoved = false;
                pressed = false;
                dragOrigin = (Vector2)evt.position;

                if (!canDrag())
                {
                    return;
                }

                // Hold the pointer, but only start the drag (ghost, drop highlights) once it has moved past the
                // threshold: a plain click must stay a click (DragGesture).
                pressed = true;
                inventorySlot.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });
            inventorySlot.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!pressed || !inventorySlot.HasPointerCapture(evt.pointerId))
                {
                    return;
                }

                if (!_dragMoved)
                {
                    if (!DragGesture.PastThreshold(dragOrigin, (Vector2)evt.position))
                    {
                        return;
                    }

                    _dragMoved = true;
                    onBegin();
                    started(dragOrigin);
                }

                moved((Vector2)evt.position);
            });
            inventorySlot.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.button != (int)MouseButton.LeftMouse || !inventorySlot.HasPointerCapture(evt.pointerId))
                {
                    return;
                }

                pressed = false;
                inventorySlot.ReleasePointer(evt.pointerId);
                if (_dragMoved)
                {
                    ended((Vector2)evt.position);
                }

                _dragGear = null;
                _dragHand = null;
            });
            inventorySlot.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                pressed = false;
                _dragGear = null;
                _dragHand = null;
            });
        }


        private static InventorySlot CreateSlot(string label, Sprite emptyIcon, float size)
        {
            return new InventorySlot { Unknown = emptyIcon == null, EmptyIcon = emptyIcon, Size = size, SlotLabel = label };
        }
    }
}
