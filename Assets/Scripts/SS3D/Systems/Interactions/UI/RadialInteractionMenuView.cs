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
    /// UI Toolkit view for the radial interaction menu: the UI bible's <c>#radial</c> wheel. A black ring carries the verbs
    /// evenly round it, each an icon over its name; a white wedge turns to the verb the pointer points at, which is a matter
    /// of the angle it sits at from the wheel's centre, not of where it is (so it can be far off the ring); a left click picks
    /// that verb, and the hole in the middle, which shows the held item and points at none, closes the wheel.
    /// <para>
    /// The wheel is a click menu: it stays up once opened until a verb is picked or something dismisses it, so the view takes
    /// the pointer itself (<see cref="RadialWheelRules.VerbAt"/> says which verb a point means) and reports
    /// <see cref="InteractionSelected"/> or <see cref="CloseRequested"/>. Opening and closing it on the right button is the
    /// subsystem's.
    /// </para>
    /// </summary>
    public sealed class RadialInteractionMenuView : IUiSurface, IInteractionMenuView
    {
        public const float MenuDiameter = RadialWheelRules.Size;
        private const float ShowDuration = 0.2f;
        private const float TurnDuration = 0.16f;
        private const string WedgeOnClass = "radial-interaction-menu__wedge--on";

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

        private VisualElement _overlayRoot;
        private VisualElement _menuRoot;
        private VisualElement _hubItem;
        private RadialWedgeElement _wedge;
        private Tweener _turn;
        private int _count;
        private Vector2 _centre;
        private int _pointed = -1;
        private float _wedgeAngle;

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
            _menuRoot = null;
            _hubItem = null;
            _wedge = null;
            _petalPool.Clear();
            _overlayRoot?.RemoveFromHierarchy();
            _overlayRoot = null;
        }

        /// <param name="heldItemIcon">The held item, drawn in the hub; null leaves the hub empty (empty hands).</param>
        public void Show(IReadOnlyList<IInteraction> interactions, InteractionEvent interactionEvent, Vector2 screenPosition, Sprite heldItemIcon = null)
        {
            if (_menuRoot == null)
            {
                return;
            }

            IsShown = true;
            PopulatePetals(interactions, interactionEvent);
            _hubItem.style.backgroundImage = heldItemIcon != null ? new StyleBackground(heldItemIcon) : StyleKeyword.None;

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

            if (_menuRoot == null)
            {
                onComplete?.Invoke();
                return;
            }

            _animator.PlayClose(_menuRoot, onComplete: () =>
            {
                ClearPetals();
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

            VisualElement hub = new();
            hub.AddToClassList("radial-interaction-menu__hub");
            hub.pickingMode = PickingMode.Ignore;

            _hubItem = new VisualElement();
            _hubItem.AddToClassList("radial-interaction-menu__hub-item");
            _hubItem.pickingMode = PickingMode.Ignore;
            hub.Add(_hubItem);

            _menuRoot.Add(disc);
            _menuRoot.Add(_wedge);
            _menuRoot.Add(hub);
            _overlayRoot.Add(_menuRoot);
        }

        private void PopulatePetals(IReadOnlyList<IInteraction> interactions, InteractionEvent interactionEvent)
        {
            ClearPetals();

            int count = Mathf.Min(interactions.Count, _maxPetals);
            _count = count;
            _wedge.Spread = RadialWheelRules.Spread(count);
            float half = MenuDiameter * 0.5f;

            for (int i = 0; i < count; i++)
            {
                IInteraction interaction = interactions[i];
                Sprite icon = interaction.GetIcon(interactionEvent);
                if (icon == null)
                {
                    icon = _missingIcon;
                }

                RadialInteractionPetal petal = GetOrCreatePetal(i);
                petal.SetInteraction(interaction, icon, interaction.GetName(interactionEvent));

                // The petal's own margins centre its box on this point (see the USS).
                Vector2 offset = RadialWheelRules.PetalOffset(i, count);
                petal.style.left = half + offset.x;
                petal.style.top = half + offset.y;
                _menuRoot.Add(petal);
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

            // Whatever is lit is what the click picks, wherever on screen it lands; in the hub nothing is, so it closes.
            int verb = RadialWheelRules.VerbAt(OffsetFromCentre(evt.position), _count);
            if (verb >= 0)
            {
                IInteraction interaction = _petalPool[verb].Interaction;
                if (interaction != null)
                {
                    InteractionSelected?.Invoke(interaction);
                    return;
                }
            }

            CloseRequested?.Invoke();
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
            Point(RadialWheelRules.VerbAt(offset, _count));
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
