using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    [UxmlElement]
    public partial class InventorySlot : VisualElement
    {
        /// <summary>
        /// The corner open button was clicked (see <see cref="ShowOpenButton"/>). The slot's own click and drag
        /// never see that press.
        /// </summary>
        public event Action OpenRequested;

        /// <summary>
        /// Right mouse button pressed on the slot (not on its open button, and not mid-drag): the host shows the
        /// item's interactions. Position is panel-space.
        /// </summary>
        public event Action<Vector2> ContextRequested;

        private readonly VisualElement _well;
        private readonly VisualElement _openButton;
        private readonly VisualElement _openButtonIcon;
        private Sprite _openButtonSprite;
        private readonly VisualElement _labelHost;
        private readonly Label _label;
        private readonly Label _unknownGlyph;
        private readonly Image _icon;
        private readonly VisualElement _takeProgress;
        private readonly VisualElement _reservedBadge;
        private readonly Label _stackCount;
        private int _stackCountValue;
        private bool _unknown = true;
        private bool _reserved;
        private float _size = 48f;
        private Sprite _emptyIcon;
        private Sprite _itemIcon;

        public InventorySlot()
        {
            AddToClassList("inventory-slot");

            _well = new VisualElement();
            _well.AddToClassList("inventory-slot__well");

            // The occupied fill (inventory-slot--filled): its own element inset by the well's border, because USS paints a
            // background under the border too, and the outline must read the same full or empty. Hosts' USS colour it.
            VisualElement fill = new();
            fill.AddToClassList("inventory-slot__fill");
            fill.pickingMode = PickingMode.Ignore;
            _well.Add(fill);

            _unknownGlyph = new Label("?");
            _unknownGlyph.AddToClassList("inventory-slot__unknown-glyph");
            _unknownGlyph.AddToClassList("font-titling");
            _well.Add(_unknownGlyph);

            _icon = new Image();
            _icon.AddToClassList("inventory-slot__icon");
            _icon.pickingMode = PickingMode.Ignore;
            _well.Add(_icon);

            _takeProgress = new VisualElement();
            _takeProgress.AddToClassList("inventory-slot__take-progress");
            _takeProgress.pickingMode = PickingMode.Ignore;
            _takeProgress.style.display = DisplayStyle.None;
            _well.Add(_takeProgress);

            _reservedBadge = new VisualElement();
            _reservedBadge.AddToClassList("inventory-slot__reserved-badge");
            _reservedBadge.pickingMode = PickingMode.Ignore;
            VisualElement reservedRing = new();
            reservedRing.AddToClassList("inventory-slot__reserved-ring");
            reservedRing.pickingMode = PickingMode.Ignore;
            VisualElement reservedSlash = new();
            reservedSlash.AddToClassList("inventory-slot__reserved-slash");
            reservedSlash.pickingMode = PickingMode.Ignore;
            _reservedBadge.Add(reservedRing);
            _reservedBadge.Add(reservedSlash);
            _well.Add(_reservedBadge);

            // Styled in InventorySlot.uss, which every host loads, so a host can restyle it (the main HUD draws it bare);
            // only whether it shows stays inline.
            _stackCount = new Label();
            _stackCount.AddToClassList("inventory-slot__stack-count");
            _stackCount.pickingMode = PickingMode.Ignore;
            _stackCount.style.display = DisplayStyle.None;
            _well.Add(_stackCount);

            // Small corner button that opens storage on the item, so the slot's own click stays take/put/use.
            _openButton = new VisualElement();
            _openButton.AddToClassList("inventory-slot__open-button");
            _openButton.style.display = DisplayStyle.None;
            _openButtonIcon = new VisualElement();
            _openButtonIcon.AddToClassList("inventory-slot__open-button-icon");
            _openButtonIcon.pickingMode = PickingMode.Ignore;
            _openButton.Add(_openButtonIcon);
            _openButton.RegisterCallback<PointerDownEvent>(OnOpenButtonPointerDown);
            _openButton.RegisterCallback<PointerUpEvent>(evt => evt.StopPropagation());
            _openButton.RegisterCallback<ClickEvent>(OnOpenButtonClick);
            _well.Add(_openButton);

            RegisterCallback<PointerDownEvent>(OnSlotPointerDown);

            // Host sizes to the slot and centers the chip; avoids UITK translate:-50% sticking to the
            // previous text width when SlotLabel changes (e.g. Head → Trucker Cap).
            _labelHost = new VisualElement();
            _labelHost.AddToClassList("inventory-slot__label-host");
            _labelHost.pickingMode = PickingMode.Ignore;

            _label = new Label();
            _label.AddToClassList("inventory-slot__label");
            _label.AddToClassList("font-body");
            _label.pickingMode = PickingMode.Ignore;
            _labelHost.Add(_label);

            Add(_well);
            Add(_labelHost);

            ApplySize(_size);
            ApplyUnknown(_unknown);
            ApplyReserved(_reserved);
            ApplyIcon();
        }

        [UxmlAttribute]
        public bool Unknown
        {
            get => _unknown;
            set
            {
                _unknown = value;
                ApplyUnknown(value);
                ApplyIcon();
            }
        }

        /// <summary>
        /// Silhouette shown while the slot is empty, dimmed - matches the design system's InventorySlot
        /// "empty" treatment. Ignored while <see cref="Unknown"/> is true.
        /// </summary>
        public Sprite EmptyIcon
        {
            get => _emptyIcon;
            set
            {
                _emptyIcon = value;
                ApplyIcon();
            }
        }

        /// <summary>
        /// Full-color icon shown once the slot holds an item. Takes priority over <see cref="EmptyIcon"/>
        /// while set, and is ignored while <see cref="Unknown"/> is true.
        /// </summary>
        public Sprite ItemIcon
        {
            get => _itemIcon;
            set
            {
                _itemIcon = value;
                ApplyIcon();
            }
        }

        /// <summary>Glyph drawn on the corner open button.</summary>
        public Sprite OpenButtonIcon
        {
            get => _openButtonSprite;
            set
            {
                _openButtonSprite = value;
                _openButtonIcon.style.backgroundImage = value != null ? new StyleBackground(value) : new StyleBackground(StyleKeyword.None);
            }
        }

        /// <summary>Shows the corner open button; set it while the slot holds an item that is itself storage.</summary>
        public bool ShowOpenButton
        {
            get => _openButton.style.display == DisplayStyle.Flex;
            set => _openButton.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Marks the open button while that storage's panel is open, so the button reads as a toggle.</summary>
        public bool OpenButtonActive
        {
            get => _openButton.ClassListContains("inventory-slot__open-button--active");
            set => _openButton.EnableInClassList("inventory-slot__open-button--active", value);
        }

        [UxmlAttribute]
        public float Size
        {
            get => _size;
            set
            {
                _size = value;
                ApplySize(value);
            }
        }

        [UxmlAttribute]
        public string SlotLabel
        {
            get => _label.text;
            set => _label.text = value;
        }

        /// <summary>
        /// 0–1 take windup progress drawn as a spinner overlay on the well. Values ≤ 0 hide it.
        /// </summary>
        public void SetTakeProgress(float progress01)
        {
            if (progress01 <= 0f)
            {
                ClearTakeProgress();
                return;
            }

            float clamped = Mathf.Clamp01(progress01);
            _takeProgress.style.display = DisplayStyle.Flex;
            _takeProgress.style.rotate = new Rotate(Angle.Degrees(clamped * 360f));
            EnableInClassList("inventory-slot--taking", true);
        }

        public void ClearTakeProgress()
        {
            _takeProgress.style.display = DisplayStyle.None;
            _takeProgress.style.rotate = new Rotate(Angle.Degrees(0f));
            EnableInClassList("inventory-slot--taking", false);
        }

        /// <summary>The item here is on its way elsewhere (a move waiting for the hand): the well is dimmed.</summary>
        public bool Pending
        {
            get => ClassListContains("inventory-slot--pending");
            set => EnableInClassList("inventory-slot--pending", value);
        }

        /// <summary>Units in the held stack; shown as "×N" in the well's corner when above 1.</summary>
        public int StackCount
        {
            get => _stackCountValue;
            set
            {
                if (_stackCountValue == value)
                {
                    return;
                }

                _stackCountValue = value;
                bool show = value > 1;
                _stackCount.text = show ? $"×{value}" : string.Empty;
                _stackCount.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// <summary>
        /// Off-hand reserved by a two-hand firearm — dims the well and shows a ban badge.
        /// </summary>
        public bool Reserved
        {
            get => _reserved;
            set
            {
                if (_reserved == value)
                {
                    return;
                }

                _reserved = value;
                ApplyReserved(value);
            }
        }

        private void OnOpenButtonPointerDown(PointerDownEvent evt)
        {
            // Keep the press away from the slot: no drag capture, no take, no context menu.
            evt.StopPropagation();
        }

        private void OnOpenButtonClick(ClickEvent evt)
        {
            evt.StopPropagation();
            if (evt.button == (int)MouseButton.LeftMouse)
            {
                OpenRequested?.Invoke();
            }
        }

        private void OnSlotPointerDown(PointerDownEvent evt)
        {
            // A right press while this slot holds a left-button drag capture belongs to that drag.
            if (evt.button != (int)MouseButton.RightMouse || this.HasPointerCapture(evt.pointerId))
            {
                return;
            }

            ContextRequested?.Invoke((Vector2)evt.position);
        }

        private void ApplySize(float size)
        {
            SetWellSize(size, size);
        }

        /// <summary>
        /// Sets the well to a non-square size (e.g. paperdoll hand slots spanning half of a 3-slot row).
        /// </summary>
        public void SetWellSize(float width, float height)
        {
            _size = Mathf.Max(width, height);
            _well.style.width = width;
            _well.style.height = height;
            _well.style.minWidth = width;
            _well.style.minHeight = height;
        }

        /// <summary>
        /// Marks a hand's well L or R in its inner top corner, as the UI bible's hands strip draws them: L on the left
        /// hand's right side, R on the right hand's left. Hosts' USS place and colour it; call it once.
        /// </summary>
        public void ShowHandMark(bool left)
        {
            Label mark = new(left ? "L" : "R");
            mark.AddToClassList("inventory-slot__hand-mark");
            mark.AddToClassList(left ? "inventory-slot__hand-mark--left" : "inventory-slot__hand-mark--right");
            mark.pickingMode = PickingMode.Ignore;
            _well.Add(mark);
        }

        private void ApplyUnknown(bool unknown)
        {
            EnableInClassList("inventory-slot--unknown", unknown);
            _unknownGlyph.style.display = unknown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void ApplyReserved(bool reserved)
        {
            EnableInClassList("inventory-slot--reserved", reserved);
            _reservedBadge.style.display = reserved ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void ApplyIcon()
        {
            // Beside the icon's placeholder class: a slot showing an item has its fill on.
            EnableInClassList("inventory-slot--filled", !_unknown && _itemIcon != null);
            if (_unknown)
            {
                _icon.style.display = DisplayStyle.None;
                return;
            }

            bool hasItem = _itemIcon != null;
            Sprite sprite = hasItem ? _itemIcon : _emptyIcon;
            if (sprite == null)
            {
                _icon.style.display = DisplayStyle.None;
                return;
            }

            _icon.sprite = sprite;
            _icon.style.display = DisplayStyle.Flex;
            _icon.EnableInClassList("inventory-slot__icon--placeholder", !hasItem);
        }
    }
}
