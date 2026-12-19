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

        /// <summary>
        /// Room around each shadow copy for its blur: a USS filter draws only inside its element, so the element is this
        /// much bigger than what it blurs.
        /// </summary>
        private const float ShadowRoom = 8f;

        private readonly VisualElement _well;
        private readonly VisualElement _lineShadow;
        private readonly VisualElement _lineShadowRing;
        private readonly Image _iconUnder;
        private readonly VisualElement _itemShadow;
        private readonly Image _itemShadowImage;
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
        private string _labelValue;
        private bool _unknown = true;
        private bool _reserved;
        private float _size = 48f;
        private Sprite _emptyIcon;
        private Sprite _itemIcon;
        private bool _emptyIconUnderItem;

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

            // The selected look's outer ring, just outside the well's line; hidden unless a host's USS shows it (the main
            // HUD's selected hand).
            VisualElement halo = new();
            halo.AddToClassList("inventory-slot__halo");
            halo.pickingMode = PickingMode.Ignore;
            _well.Add(halo);

            // A soft dark shadow under the slot's line and under the item, for contrast over the world (owner, 2026-12-15:
            // "can be faked"). USS has no box-shadow or drop-shadow, so each is a black copy blurred by a USS filter
            // (InventorySlot.uss), kept on the well's and the icon's layout (FollowWell, FollowIcon). The line's copy is
            // drawn before the well, so the line stays on top; the item's is in the well, over the fill and under the icon.
            // A dedicated server has no shader for UI Toolkit's filter: blur(), and building a slot styled with it threw
            // there, so its copies stay unclassed (unblurred and unseen anyway).
            _lineShadow = new VisualElement();
#if !UNITY_SERVER
            _lineShadow.AddToClassList("inventory-slot__line-shadow");
#endif
            _lineShadow.pickingMode = PickingMode.Ignore;
            _lineShadowRing = new VisualElement();
            _lineShadowRing.AddToClassList("inventory-slot__line-shadow-ring");
            _lineShadowRing.pickingMode = PickingMode.Ignore;
            _lineShadow.Add(_lineShadowRing);

            // The empty glyph kept under the item, for a host that asks (EmptyIconUnderItem).
            _iconUnder = new Image { pickingMode = PickingMode.Ignore };
            _iconUnder.AddToClassList("inventory-slot__icon-under");
            _iconUnder.AddToClassList("inventory-slot__icon--placeholder");
            _iconUnder.style.display = DisplayStyle.None;
            _well.Add(_iconUnder);

            _itemShadow = new VisualElement();
#if !UNITY_SERVER
            _itemShadow.AddToClassList("inventory-slot__item-shadow");
#endif
            _itemShadow.pickingMode = PickingMode.Ignore;
            _itemShadow.style.display = DisplayStyle.None;
            _itemShadowImage = new Image { tintColor = Color.black, pickingMode = PickingMode.Ignore };
            _itemShadowImage.AddToClassList("inventory-slot__item-shadow-image");
            _itemShadow.Add(_itemShadowImage);
            _well.Add(_itemShadow);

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

            Add(_lineShadow);
            Add(_well);
            Add(_labelHost);

            _well.RegisterCallback<GeometryChangedEvent>(_ => FollowWell());
            _icon.RegisterCallback<GeometryChangedEvent>(_ => FollowIcon());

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

        /// <summary>
        /// Keeps <see cref="EmptyIcon"/> showing, dimmed as while empty, under the item the slot holds (the HUD's pockets,
        /// owner 2026-12-16). Hosts place it with <c>inventory-slot__icon-under</c>.
        /// </summary>
        public bool EmptyIconUnderItem
        {
            get => _emptyIconUnderItem;
            set
            {
                _emptyIconUnderItem = value;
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

        /// <summary>Units in the held stack; shown as "×N" in the well's corner when above 1 (<see cref="Label"/>).</summary>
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
                Label = SlotLabelRules.StackCount(value);
            }
        }

        /// <summary>
        /// The short text in the well's corner, or none: a stack's "×N", a vessel's pour amount ("10 mL"; chemistry §11).
        /// </summary>
        public string Label
        {
            get => _labelValue;
            set
            {
                if (_labelValue == value)
                {
                    return;
                }

                _labelValue = value;
                bool show = !string.IsNullOrEmpty(value);
                _stackCount.text = show ? value : string.Empty;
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

        /// <summary>The line's shadow on the well: the same box and corners, with room for the blur all round.</summary>
        private void FollowWell()
        {
            Rect well = _well.layout;
            if (float.IsNaN(well.width))
            {
                return;
            }

            IResolvedStyle wellStyle = _well.resolvedStyle;
            PlaceAround(_lineShadow, well.x - resolvedStyle.borderLeftWidth, well.y - resolvedStyle.borderTopWidth, well.size);
            _lineShadowRing.style.left = ShadowRoom;
            _lineShadowRing.style.top = ShadowRoom;
            _lineShadowRing.style.width = well.width;
            _lineShadowRing.style.height = well.height;
            _lineShadowRing.style.borderTopLeftRadius = wellStyle.borderTopLeftRadius;
            _lineShadowRing.style.borderTopRightRadius = wellStyle.borderTopRightRadius;
            _lineShadowRing.style.borderBottomLeftRadius = wellStyle.borderBottomLeftRadius;
            _lineShadowRing.style.borderBottomRightRadius = wellStyle.borderBottomRightRadius;
        }

        /// <summary>The item's shadow on the icon: the same box, so the sprite scales and centres the same way.</summary>
        private void FollowIcon()
        {
            Rect icon = _icon.layout;
            if (float.IsNaN(icon.width))
            {
                return;
            }

            IResolvedStyle wellStyle = _well.resolvedStyle;
            PlaceAround(_itemShadow, icon.x - wellStyle.borderLeftWidth, icon.y - wellStyle.borderTopWidth, icon.size);
            _itemShadowImage.style.left = ShadowRoom;
            _itemShadowImage.style.top = ShadowRoom;
            _itemShadowImage.style.width = icon.width;
            _itemShadowImage.style.height = icon.height;
        }

        /// <summary>
        /// Puts an absolute shadow element over a box at (<paramref name="left"/>, <paramref name="top"/>) in its parent's
        /// padding box, <see cref="ShadowRoom"/> bigger on every side.
        /// </summary>
        private static void PlaceAround(VisualElement shadow, float left, float top, Vector2 size)
        {
            shadow.style.left = left - ShadowRoom;
            shadow.style.top = top - ShadowRoom;
            shadow.style.width = size.x + (2f * ShadowRoom);
            shadow.style.height = size.y + (2f * ShadowRoom);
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
            bool showsItem = !_unknown && _itemIcon != null;
            EnableInClassList("inventory-slot--filled", showsItem);
            _itemShadowImage.sprite = showsItem ? _itemIcon : null;
            _itemShadow.style.display = showsItem ? DisplayStyle.Flex : DisplayStyle.None;
            bool glyphUnder = showsItem && _emptyIconUnderItem && _emptyIcon != null;
            _iconUnder.sprite = glyphUnder ? _emptyIcon : null;
            _iconUnder.style.display = glyphUnder ? DisplayStyle.Flex : DisplayStyle.None;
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
