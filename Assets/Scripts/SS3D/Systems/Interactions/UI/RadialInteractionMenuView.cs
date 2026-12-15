using System;
using System.Collections.Generic;
using DG.Tweening;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.UI.Shell;
using SS3D.Systems.Inputs;
using SS3D.UI.Shell.Animation;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Interactions.UI
{
    /// <summary>
    /// UI Toolkit view for the radial interaction menu: the UI bible's <c>#radial</c> wheel with generic nested
    /// category navigation. A black ring carries the current level's petals evenly round it, each an icon over its name;
    /// a white wedge turns to the petal the pointer points at. Clicking a category replaces the wheel's contents in place
    /// and displays the current category + back navigation cue in the hub without obscuring the held-item preview;
    /// clicking the hub returns to the parent level (or closes the wheel at the root); clicking a leaf fires
    /// <see cref="InteractionSelected"/>.
    /// </summary>
    public sealed class RadialInteractionMenuView : IUiSurface, IInteractionMenuView
    {
        public const float MenuDiameter = RadialWheelRules.Size;
        private const float ShowDuration = 0.2f;
        private const float TurnDuration = 0.16f;
        private const string WedgeOnClass = "radial-interaction-menu__wedge--on";
        private const string HubSubmenuClass = "radial-interaction-menu__hub--submenu";
        private const string HubBackHoverClass = "radial-interaction-menu__hub--back-hover";
        private const string HubItemSubmenuClass = "radial-interaction-menu__hub-item--submenu";

        private readonly StyleSheet _menuStyleSheet;
        private readonly Sprite _missingIcon;
        private readonly int _maxPetals;

        private readonly PanelAnimator _animator = new(new PanelAnimatorConfig
        {
            Duration = ShowDuration,
            OpenScaleFrom = 0f,
            OpenTranslateYFrom = 0f,
            Ease = Ease.OutCirc,
        });

        private readonly List<RadialInteractionPetal> _petalPool = new();
        private readonly RadialMenuNavigator _navigator = new();

        private VisualElement _overlayRoot;
        private VisualElement _menuRoot;
        private VisualElement _hub;
        private VisualElement _hubItem;
        private Label _hubCategory;
        private Label _hubBack;
        private RadialWedgeElement _wedge;
        private Tweener _turn;
        private int _count;
        private Vector2 _centre;
        private int _pointed = -1;
        private float _wedgeAngle;
        private bool _hoveringHub;

        public RadialInteractionMenuView(StyleSheet menuStyleSheet, Sprite missingIcon, int maxPetals = 12)
        {
            _menuStyleSheet = menuStyleSheet;
            _missingIcon = missingIcon;
            _maxPetals = maxPetals;
        }

        public event Action CloseRequested;
        public event Action<IInteraction> InteractionSelected;

        public float MenuHeight => MenuDiameter;

        /// <summary>The wheel is up: set by <see cref="Show"/>, cleared as <see cref="Hide"/> starts (before its animation ends).</summary>
        public bool IsShown { get; private set; }

        /// <summary>Current submenu depth (0 at root).</summary>
        public int NavigationDepth => _navigator.Depth;

        /// <summary>Label of the active category while inside a submenu, or empty at root.</summary>
        public string CurrentCategoryLabel => _navigator.CurrentCategoryLabel;

        /// <summary>Presentation nodes currently displayed on the wheel.</summary>
        public IReadOnlyList<RadialMenuNode> CurrentNodes => _navigator.CurrentNodes;

        /// <summary>Activates petal <paramref name="index"/> using the same selection path as a left-click.</summary>
        public bool TrySelectIndexForTesting(int index)
        {
            if (!IsShown || index < 0 || index >= _count)
            {
                return false;
            }

            RadialSelectResult result = _navigator.Select(index);
            if (result.Kind == RadialSelectKind.OpenedCategory)
            {
                SwitchSubmenuLevel(Vector2.zero);
                return true;
            }

            if (result.Kind == RadialSelectKind.SelectedInteraction && result.Interaction != null)
            {
                InteractionSelected?.Invoke(result.Interaction);
                return true;
            }

            return false;
        }

        /// <summary>Clicks the central hub: navigates back one level in a submenu, or requests close at root.</summary>
        public bool TryClickHubForTesting()
        {
            if (!IsShown)
            {
                return false;
            }

            if (_navigator.TryGoBack())
            {
                SwitchSubmenuLevel(Vector2.zero);
                return true;
            }

            CloseRequested?.Invoke();
            return true;
        }

        public void Attach(VisualElement layerRoot)
        {
            _overlayRoot = new VisualElement { name = "radial-interaction-menu-surface" };
            _overlayRoot.style.position = Position.Absolute;
            _overlayRoot.style.left = 0;
            _overlayRoot.style.top = 0;
            _overlayRoot.style.right = 0;
            _overlayRoot.style.bottom = 0;
            _overlayRoot.pickingMode = PickingMode.Ignore;

            if (_menuStyleSheet != null)
            {
                _overlayRoot.styleSheets.Add(_menuStyleSheet);
            }

            // The overlay is the whole screen while the wheel is up, so the pointer is read here wherever it is: on the ring,
            // in the hub or far off it. Nothing inside takes the pointer itself.
            _overlayRoot.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _overlayRoot.RegisterCallback<ClickEvent>(OnClick);

            layerRoot.Add(_overlayRoot);

            BuildMenuTree();
            SetOverlayInteractive(false);
        }

        public void Detach()
        {
            KillTurn();
            _animator.CancelImmediate();
            IsShown = false;
            _navigator.Clear();
            _menuRoot = null;
            _hub = null;
            _hubItem = null;
            _hubCategory = null;
            _hubBack = null;
            _wedge = null;
            _petalPool.Clear();
            _overlayRoot?.RemoveFromHierarchy();
            _overlayRoot = null;
        }

        /// <param name="heldItemIcon">The held item, drawn in the hub; null leaves the hub empty (empty hands).</param>
        public void Show(IReadOnlyList<IInteraction> interactions, InteractionEvent interactionEvent, Vector2 screenPosition, Sprite heldItemIcon = null)
        {
            RadialMenuNode root = RadialMenuTreeBuilder.Build(interactions, interactionEvent);
            ShowTree(root, screenPosition, heldItemIcon);
        }

        /// <summary>Shows a pre-built nested <see cref="RadialMenuNode"/> tree at <paramref name="screenPosition"/>.</summary>
        public void ShowTree(RadialMenuNode root, Vector2 screenPosition, Sprite heldItemIcon = null)
        {
            if (_menuRoot == null || root == null || root.Children.Count == 0)
            {
                return;
            }

            IsShown = true;
            _navigator.Reset(root);
            _hubItem.style.backgroundImage = heldItemIcon != null ? new StyleBackground(heldItemIcon) : StyleKeyword.None;

            RenderCurrentLevel();

            Vector2 pointerOffset = PositionAt(screenPosition);
            SetOverlayInteractive(true);
            _animator.PlayOpen(_menuRoot);

            // Opened near an edge the wheel is pushed in, which can leave the pointer on the band already.
            PointAt(pointerOffset);
        }

        public void Hide(Action onComplete = null)
        {
            IsShown = false;
            Point(-1);
            SetHubHover(false);

            if (_menuRoot == null)
            {
                _navigator.Clear();
                onComplete?.Invoke();
                return;
            }

            _animator.PlayClose(_menuRoot, onComplete: () =>
            {
                if (IsShown)
                {
                    return;
                }

                _navigator.Clear();
                ClearPetals();
                UpdateHubState();
                SetOverlayInteractive(false);
                onComplete?.Invoke();
            });
        }

        private void BuildMenuTree()
        {
            _menuRoot = new VisualElement();
            _menuRoot.AddToClassList("radial-interaction-menu");
            _menuRoot.pickingMode = PickingMode.Position;
            _menuRoot.style.display = DisplayStyle.None;

            VisualElement disc = new();
            disc.AddToClassList("radial-interaction-menu__disc");
            disc.pickingMode = PickingMode.Ignore;

            _wedge = new RadialWedgeElement();

            _hub = new VisualElement();
            _hub.AddToClassList("radial-interaction-menu__hub");
            _hub.pickingMode = PickingMode.Ignore;

            _hubItem = new VisualElement();
            _hubItem.AddToClassList("radial-interaction-menu__hub-item");
            _hubItem.pickingMode = PickingMode.Ignore;

            _hubCategory = new Label();
            _hubCategory.AddToClassList("radial-interaction-menu__hub-category");
            _hubCategory.pickingMode = PickingMode.Ignore;
            _hubCategory.style.display = DisplayStyle.None;

            _hubBack = new Label("< BACK");
            _hubBack.AddToClassList("radial-interaction-menu__hub-back");
            _hubBack.pickingMode = PickingMode.Ignore;
            _hubBack.style.display = DisplayStyle.None;

            _hub.Add(_hubCategory);
            _hub.Add(_hubItem);
            _hub.Add(_hubBack);

            _menuRoot.Add(disc);
            _menuRoot.Add(_wedge);
            _menuRoot.Add(_hub);
            _overlayRoot.Add(_menuRoot);
        }

        private void RenderCurrentLevel()
        {
            ClearPetals();

            IReadOnlyList<RadialMenuNode> nodes = _navigator.CurrentNodes;
            int count = Mathf.Min(nodes.Count, _maxPetals);
            _count = count;
            _wedge.Spread = RadialWheelRules.Spread(count);
            float half = MenuDiameter * 0.5f;

            for (int i = 0; i < count; i++)
            {
                RadialInteractionPetal petal = GetOrCreatePetal(i);
                petal.SetNode(nodes[i], _missingIcon);

                // The petal's own margins centre its box on this point (see the USS).
                Vector2 offset = RadialWheelRules.PetalOffset(i, count);
                petal.style.left = half + offset.x;
                petal.style.top = half + offset.y;
                _menuRoot.Add(petal);
            }

            UpdateHubState();
        }

        private void UpdateHubState()
        {
            if (_hub == null)
            {
                return;
            }

            bool inSubmenu = !_navigator.IsAtRoot;
            _hub.EnableInClassList(HubSubmenuClass, inSubmenu);
            _hubItem.EnableInClassList(HubItemSubmenuClass, inSubmenu);
            _hubCategory.text = inSubmenu ? _navigator.CurrentCategoryLabel : string.Empty;
            _hubCategory.style.display = inSubmenu ? DisplayStyle.Flex : DisplayStyle.None;
            _hubBack.style.display = inSubmenu ? DisplayStyle.Flex : DisplayStyle.None;
            if (!inSubmenu)
            {
                SetHubHover(false);
            }
        }

        private RadialInteractionPetal GetOrCreatePetal(int index)
        {
            while (_petalPool.Count <= index)
            {
                _petalPool.Add(new RadialInteractionPetal());
            }

            return _petalPool[index];
        }

        private void ClearPetals()
        {
            _count = 0;
            foreach (RadialInteractionPetal petal in _petalPool)
            {
                petal.ResetPetal();
                petal.RemoveFromHierarchy();
            }
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (IsShown && _menuRoot != null)
            {
                PointAt(OffsetFromCentre(evt.position));
            }
        }

        private void OnClick(ClickEvent evt)
        {
            // The right button's click is not a pick: pressing it again is the subsystem's cancel.
            if (!IsShown || _menuRoot == null || evt.button != 0)
            {
                return;
            }

            evt.StopPropagation();

            Vector2 offset = OffsetFromCentre(evt.position);
            int verb = RadialWheelRules.VerbAt(offset, _count);
            if (verb >= 0)
            {
                RadialSelectResult result = _navigator.Select(verb);
                if (result.Kind == RadialSelectKind.OpenedCategory)
                {
                    SwitchSubmenuLevel(offset);
                    return;
                }

                if (result.Kind == RadialSelectKind.SelectedInteraction && result.Interaction != null)
                {
                    InteractionSelected?.Invoke(result.Interaction);
                    return;
                }
            }

            // Hub click: navigate up one level inside submenus, or close at the root.
            if (_navigator.TryGoBack())
            {
                SwitchSubmenuLevel(offset);
                return;
            }

            CloseRequested?.Invoke();
        }

        private void SwitchSubmenuLevel(Vector2 pointerOffset)
        {
            KillTurn();
            _pointed = -1;
            _wedge?.EnableInClassList(WedgeOnClass, false);
            RenderCurrentLevel();
            PointAt(pointerOffset);
        }

        /// <summary>
        /// How far, and which way, <paramref name="panelPosition"/> is from the wheel's centre. Measured in the overlay's own
        /// space, not through the wheel's transform: that is scaled up from nothing while the wheel opens, which would stretch
        /// the hub and everything else with it.
        /// </summary>
        private Vector2 OffsetFromCentre(Vector2 panelPosition) => _overlayRoot.WorldToLocal(panelPosition) - _centre;

        /// <summary>Lights the verb that <paramref name="offset"/> (from the wheel's centre) points at, or none in the hub.</summary>
        private void PointAt(Vector2 offset)
        {
            int verb = RadialWheelRules.VerbAt(offset, _count);
            Point(verb);
            SetHubHover(verb < 0 && !_navigator.IsAtRoot);
        }

        private void SetHubHover(bool hovering)
        {
            if (_hoveringHub == hovering)
            {
                return;
            }

            _hoveringHub = hovering;
            _hub?.EnableInClassList(HubBackHoverClass, hovering);
        }

        /// <summary>
        /// Turns the wedge to <paramref name="verb"/>, or puts it out when the pointer is in the hub, so what is lit is what a
        /// click does. It fades in already pointing at its verb, and turns the short way between two.
        /// </summary>
        private void Point(int verb)
        {
            if (verb == _pointed || _wedge == null)
            {
                return;
            }

            bool wasOn = _pointed >= 0;
            _pointed = verb;
            _wedge.EnableInClassList(WedgeOnClass, verb >= 0);
            if (verb < 0)
            {
                return;
            }

            float target = RadialWheelRules.TurnTo(_wedgeAngle, RadialWheelRules.AngleOf(verb, _count));
            KillTurn();
            if (!wasOn)
            {
                SetWedgeAngle(target);
                return;
            }

            _turn = DOTween.To(() => _wedgeAngle, SetWedgeAngle, target, TurnDuration).SetEase(Ease.OutCubic).SetUpdate(true);
        }

        private void SetWedgeAngle(float degrees)
        {
            _wedgeAngle = degrees;
            if (_wedge != null)
            {
                _wedge.style.rotate = new Rotate(Angle.Degrees(degrees));
            }
        }

        private void KillTurn()
        {
            _turn?.Kill();
            _turn = null;
        }

        /// <returns>The pointer's offset from the wheel's centre once the wheel is placed (not zero where it was pushed in).</returns>
        /// <remarks>Leaves <see cref="_centre"/> at the wheel's centre in the overlay's space, which the picking measures from.</remarks>
        private Vector2 PositionAt(Vector2 screenPosition)
        {
            if (_overlayRoot.panel == null)
                return Vector2.zero;

            Vector2 pointer = _overlayRoot.WorldToLocal(InputInterface.ScreenToPanel(_overlayRoot.panel, screenPosition));
            Vector2 centre = pointer;
            float half = MenuDiameter * 0.5f;

            // Keep the whole wheel on screen: opened from a HUD slot at the bottom edge, half of it used to hang below.
            Rect bounds = _overlayRoot.layout;
            if (bounds.width >= MenuDiameter && bounds.height >= MenuDiameter)
            {
                centre.x = Mathf.Clamp(centre.x, half, bounds.width - half);
                centre.y = Mathf.Clamp(centre.y, half, bounds.height - half);
            }

            _menuRoot.style.left = centre.x - half;
            _menuRoot.style.top = centre.y - half;
            _menuRoot.style.bottom = StyleKeyword.Auto;
            _centre = centre;
            return pointer - centre;
        }

        private void SetOverlayInteractive(bool interactive)
        {
            if (_overlayRoot == null || _menuRoot == null)
            {
                return;
            }

            _overlayRoot.pickingMode = interactive ? PickingMode.Position : PickingMode.Ignore;
            _menuRoot.style.display = interactive ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
