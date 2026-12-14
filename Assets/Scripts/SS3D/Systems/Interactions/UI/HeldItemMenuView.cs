using System;
using System.Collections.Generic;
using DG.Tweening;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.UI.Shell;
using SS3D.UI.Shell.Animation;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Interactions.UI
{
    /// <summary>
    /// UI Toolkit view for the held item menu: the UI bible's <c>#held</c> specimen (owner, 2026-12-14). What the item in the
    /// active hand can do, in a row over that hand: the radial's black band unrolled into a bar of verb containers, its white
    /// wedge a lit container that slides to the verb under the pointer, its petals the same icon over name, and a caret
    /// pointing down at the hand. No hub: the item is right under it, in the hand.
    /// <para>
    /// A click menu like the wheel: it stays up once opened, the view takes the pointer itself
    /// (<see cref="HeldItemMenuRules.VerbAt"/> says which verb a point means), and a left click picks the lit verb or, off the
    /// bar, closes it. Opening and closing it on the right button is <see cref="RadialInteractionSubSystem"/>'s.
    /// </para>
    /// </summary>
    public sealed class HeldItemMenuView : IUiSurface, IInteractionMenuView
    {
        private const float ShowDuration = 0.16f;
        private const float SlideDuration = 0.16f;
        private const float CaretWidth = 24f;
        private const float CaretOverlap = 5f;
        private const string SliceOnClass = "held-item-menu__slice--on";

        private readonly StyleSheet _styleSheet;
        private readonly Sprite _missingIcon;
        private readonly int _maxVerbs;

        // The radial's scale-in, from 90 % (the bible's held-pop), out of the caret.
        private readonly PanelAnimator _animator = new(new PanelAnimatorConfig
        {
            Duration = ShowDuration,
            OpenScaleFrom = 0.9f,
            OpenTranslateYFrom = 0f,
            Ease = Ease.OutCubic,
        });

        private readonly List<Verb> _verbPool = new();

        private VisualElement _overlayRoot;
        private VisualElement _menuRoot;
        private VisualElement _bar;
        private VisualElement _slice;
        private VisualElement _caret;
        private Tweener _slide;
        private int _count;
        private Vector2 _barOrigin;
        private int _pointed = -1;
        private float _sliceX;

        public HeldItemMenuView(StyleSheet styleSheet, Sprite missingIcon, int maxVerbs = 12)
        {
            _styleSheet = styleSheet;
            _missingIcon = missingIcon;
            _maxVerbs = maxVerbs;
        }

        public event Action CloseRequested;

        public event Action<IInteraction> InteractionSelected;

        public bool IsShown { get; private set; }

        public void Attach(VisualElement layerRoot)
        {
            _overlayRoot = new VisualElement { name = "held-item-menu-surface" };
            _overlayRoot.style.position = Position.Absolute;
            _overlayRoot.style.left = 0;
            _overlayRoot.style.top = 0;
            _overlayRoot.style.right = 0;
            _overlayRoot.style.bottom = 0;
            _overlayRoot.pickingMode = PickingMode.Ignore;

            if (_styleSheet != null)
            {
                _overlayRoot.styleSheets.Add(_styleSheet);
            }

            // The overlay is the whole screen while the row is up, so a click off the bar closes it; nothing inside takes the
            // pointer itself.
            _overlayRoot.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _overlayRoot.RegisterCallback<ClickEvent>(OnClick);

            layerRoot.Add(_overlayRoot);

            BuildMenuTree();
            SetOverlayInteractive(false);
        }

        public void Detach()
        {
            KillSlide();
            _animator.CancelImmediate();
            IsShown = false;
            _menuRoot = null;
            _bar = null;
            _slice = null;
            _caret = null;
            _verbPool.Clear();
            _overlayRoot?.RemoveFromHierarchy();
            _overlayRoot = null;
        }

        /// <param name="handWell">The active hand's well, in panel space (its <c>worldBound</c>): the row opens over it.</param>
        public void Show(IReadOnlyList<IInteraction> interactions, InteractionEvent interactionEvent, Rect handWell)
        {
            if (_menuRoot == null)
            {
                return;
            }

            IsShown = true;
            PopulateVerbs(interactions, interactionEvent);
            PositionOver(handWell);
            SetOverlayInteractive(true);
            _animator.PlayOpen(_menuRoot);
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

            // Lets go of the pointer now, not when the fade ends: the wheel can open under it in the meantime (its overlay is
            // attached first, so this one sits on top and would take its pointer).
            _overlayRoot.pickingMode = PickingMode.Ignore;
            _animator.PlayClose(_menuRoot, onComplete: () =>
            {
                ClearVerbs();
                SetOverlayInteractive(false);
                onComplete?.Invoke();
            });
        }

        private void BuildMenuTree()
        {
            _menuRoot = new VisualElement();
            _menuRoot.AddToClassList("held-item-menu");
            _menuRoot.pickingMode = PickingMode.Ignore;
            _menuRoot.style.display = DisplayStyle.None;

            _bar = new VisualElement();
            _bar.AddToClassList("held-item-menu__band");
            _bar.pickingMode = PickingMode.Ignore;

            _slice = new VisualElement();
            _slice.AddToClassList("held-item-menu__slice");
            _slice.pickingMode = PickingMode.Ignore;
            _bar.Add(_slice);

            _caret = new VisualElement();
            _caret.AddToClassList("held-item-menu__caret");
            _caret.pickingMode = PickingMode.Ignore;

            _menuRoot.Add(_bar);
            _menuRoot.Add(_caret);
            _overlayRoot.Add(_menuRoot);
        }

        private void PopulateVerbs(IReadOnlyList<IInteraction> interactions, InteractionEvent interactionEvent)
        {
            ClearVerbs();

            int count = Mathf.Min(interactions.Count, _maxVerbs);
            _count = count;
            for (int i = 0; i < count; i++)
            {
                IInteraction interaction = interactions[i];
                Sprite icon = interaction.GetIcon(interactionEvent);
                Verb verb = GetOrCreateVerb(i);
                verb.Set(interaction, icon != null ? icon : _missingIcon, interaction.GetName(interactionEvent));
                _bar.Add(verb.Root);
            }
        }

        private Verb GetOrCreateVerb(int index)
        {
            while (_verbPool.Count <= index)
            {
                _verbPool.Add(new Verb());
            }

            return _verbPool[index];
        }

        private void ClearVerbs()
        {
            _count = 0;
            foreach (Verb verb in _verbPool)
            {
                verb.Clear();
                verb.Root.RemoveFromHierarchy();
            }
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (IsShown && _menuRoot != null)
            {
                Point(HeldItemMenuRules.VerbAt(OffsetFromBar(evt.position), _count));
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

            int verb = HeldItemMenuRules.VerbAt(OffsetFromBar(evt.position), _count);
            IInteraction interaction = verb >= 0 ? _verbPool[verb].Interaction : null;
            if (interaction != null)
            {
                InteractionSelected?.Invoke(interaction);
                return;
            }

            CloseRequested?.Invoke();
        }

        /// <summary>
        /// <paramref name="panelPosition"/> from the bar's top-left corner, in the overlay's own space: not through the bar's
        /// transform, which is scaled up while the row opens.
        /// </summary>
        private Vector2 OffsetFromBar(Vector2 panelPosition) => _overlayRoot.WorldToLocal(panelPosition) - _barOrigin;

        /// <summary>
        /// Lights <paramref name="verb"/>'s container, or puts the light out off the bar, so what is lit is what a click does. It
        /// fades in on its container and slides between two.
        /// </summary>
        private void Point(int verb)
        {
            if (verb == _pointed || _slice == null)
            {
                return;
            }

            bool wasOn = _pointed >= 0;
            _pointed = verb;
            _slice.EnableInClassList(SliceOnClass, verb >= 0);
            if (verb < 0)
            {
                return;
            }

            float target = HeldItemMenuRules.CellLeft(verb) - HeldItemMenuRules.Pad;
            KillSlide();
            if (!wasOn)
            {
                SetSliceX(target);
                return;
            }

            _slide = DOTween.To(() => _sliceX, SetSliceX, target, SlideDuration).SetEase(Ease.OutCubic).SetUpdate(true);
        }

        private void SetSliceX(float x)
        {
            _sliceX = x;
            if (_slice != null)
            {
                _slice.style.translate = new Translate(x, 0f);
            }
        }

        private void KillSlide()
        {
            _slide?.Kill();
            _slide = null;
        }

        /// <summary>Centres the bar over <paramref name="handWell"/> (panel space) and points the caret at the hand's centre.</summary>
        private void PositionOver(Rect handWell)
        {
            Vector2 min = _overlayRoot.WorldToLocal(handWell.min);
            Vector2 max = _overlayRoot.WorldToLocal(handWell.max);
            Rect well = Rect.MinMaxRect(min.x, min.y, max.x, max.y);

            float width = HeldItemMenuRules.BarWidth(_count);
            _barOrigin = HeldItemMenuRules.Place(well, _count, _overlayRoot.layout.width);
            _menuRoot.style.left = _barOrigin.x;
            _menuRoot.style.top = _barOrigin.y;
            _menuRoot.style.width = width;

            // Pushed in from a screen edge, the bar is off centre but the caret still points at the hand.
            float caretLeft = Mathf.Clamp(well.center.x - _barOrigin.x - (CaretWidth * 0.5f), 0f, Mathf.Max(0f, width - CaretWidth));
            _caret.style.left = caretLeft;
            _caret.style.top = HeldItemMenuRules.BarHeight - CaretOverlap;
            _menuRoot.style.transformOrigin = new TransformOrigin(caretLeft + (CaretWidth * 0.5f), Length.Percent(100f));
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

        /// <summary>One verb's container: the radial petal's icon over name. It draws only; the view does the picking.</summary>
        private sealed class Verb
        {
            private readonly VisualElement _icon;
            private readonly Label _label;

            public Verb()
            {
                Root = new VisualElement();
                Root.AddToClassList("held-item-menu__verb");
                Root.pickingMode = PickingMode.Ignore;

                _icon = new VisualElement();
                _icon.AddToClassList("held-item-menu__icon");
                _icon.pickingMode = PickingMode.Ignore;

                _label = new Label();
                _label.AddToClassList("held-item-menu__label");
                _label.pickingMode = PickingMode.Ignore;

                Root.Add(_icon);
                Root.Add(_label);
            }

            public VisualElement Root { get; }

            public IInteraction Interaction { get; private set; }

            public void Set(IInteraction interaction, Sprite icon, string label)
            {
                Interaction = interaction;
                _icon.style.backgroundImage = icon != null ? new StyleBackground(icon) : StyleKeyword.None;
                _label.text = label ?? string.Empty;
            }

            public void Clear()
            {
                Interaction = null;
                _icon.style.backgroundImage = StyleKeyword.None;
                _label.text = string.Empty;
            }
        }
    }
}
