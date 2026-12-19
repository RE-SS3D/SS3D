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
    /// UI Toolkit view for the held item menu: the UI bible's <c>#held</c> specimen (owner, 2026-12-14). What an item on you can
    /// do, in a row over the inventory slot it was right-clicked in (a hand, a gear or equipment slot, a storage cell): the
    /// radial's black band unrolled into a bar of verb containers, its white wedge a lit container that slides to the verb
    /// under the pointer, its petals the same icon over name, and a caret pointing down at the slot. No hub: the item is
    /// right under it.
    /// <para>
    /// A click menu like the wheel: it stays up once opened, the view takes the pointer itself
    /// (<see cref="HeldItemMenuRules.VerbAt"/> says which verb a point means), and a left click picks the lit verb or, off the
    /// bar, closes it. Opening and closing it on the right button is <see cref="RadialInteractionSubSystem"/>'s.
    /// </para>
    /// <para>
    /// Categories open as the wheel's do (<see cref="RadialMenuNavigator"/>): picking one, a held mug's Amount, lays the row out
    /// again with its entries, after a Back container standing in for the wheel's hub.
    /// </para>
    /// <para>
    /// A container grows with a long name, so the bar's width is only known once it is laid out: it is placed as it opens from
    /// its last width and placed again when its layout changes (<see cref="OnBarLaidOut"/>).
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
        private readonly List<Rect> _cells = new();
        private readonly RadialMenuNavigator _navigator = new();

        private VisualElement _overlayRoot;
        private VisualElement _menuRoot;
        private VisualElement _bar;
        private VisualElement _slice;
        private VisualElement _caret;
        private Tweener _slide;
        private int _count;
        private Rect _slot;
        private Vector2 _barOrigin;
        private int _pointed = -1;
        private Vector2 _sliceSpan;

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
            _bar?.UnregisterCallback<GeometryChangedEvent>(OnBarLaidOut);
            _navigator.Clear();
            _menuRoot = null;
            _bar = null;
            _slice = null;
            _caret = null;
            _verbPool.Clear();
            _overlayRoot?.RemoveFromHierarchy();
            _overlayRoot = null;
        }

        /// <param name="slot">The right-clicked inventory slot, in panel space (its <c>worldBound</c>): the row opens over it.</param>
        public void Show(IReadOnlyList<IInteraction> interactions, InteractionEvent interactionEvent, Rect slot)
        {
            if (_menuRoot == null)
            {
                return;
            }

            IsShown = true;
            Vector2 min = _overlayRoot.WorldToLocal(slot.min);
            Vector2 max = _overlayRoot.WorldToLocal(slot.max);
            _slot = Rect.MinMaxRect(min.x, min.y, max.x, max.y);

            _navigator.Reset(RadialMenuTreeBuilder.Build(interactions, interactionEvent));
            PopulateVerbs();
            PlaceOverSlot();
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
                _navigator.Clear();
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
            _bar.RegisterCallback<GeometryChangedEvent>(OnBarLaidOut);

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

        /// <summary>Lays out the navigator's current level: its nodes, after Back inside a category.</summary>
        private void PopulateVerbs()
        {
            ClearVerbs();

            IReadOnlyList<RadialMenuNode> nodes = _navigator.CurrentNodes;
            bool atRoot = _navigator.IsAtRoot;
            int count = HeldItemMenuRules.CellCount(nodes.Count, atRoot, _maxVerbs);
            _count = count;
            for (int i = 0; i < count; i++)
            {
                int node = HeldItemMenuRules.NodeAt(i, atRoot);
                Verb verb = GetOrCreateVerb(i);
                if (node < 0)
                {
                    Sprite back = InteractionIconLookup.Return;
                    verb.Set(back != null ? back : _missingIcon, "Back");
                }
                else
                {
                    verb.Set(nodes[node].Icon != null ? nodes[node].Icon : _missingIcon, nodes[node].Label);
                }

                _bar.Add(verb.Root);
            }
        }

        /// <summary>A category picked or Back: the row shows the other level in place, its light put out until the pointer moves.</summary>
        private void SwitchLevel()
        {
            Point(-1);
            KillSlide();
            PopulateVerbs();
            PlaceOverSlot();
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

        /// <summary>The bar's size or its containers' changed (new verbs, a longer name): place it again and keep the light on its verb.</summary>
        private void OnBarLaidOut(GeometryChangedEvent evt)
        {
            if (!IsShown)
            {
                return;
            }

            PlaceOverSlot();
            if (_pointed >= 0 && TryGetCell(_pointed, out Rect cell))
            {
                KillSlide();
                SetSlice(new Vector2(cell.x, cell.width));
            }
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (IsShown && _menuRoot != null)
            {
                Point(VerbAt(evt.position));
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

            int verb = VerbAt(evt.position);
            if (verb < 0)
            {
                CloseRequested?.Invoke();
                return;
            }

            int node = HeldItemMenuRules.NodeAt(verb, _navigator.IsAtRoot);
            if (node < 0)
            {
                if (_navigator.TryGoBack())
                {
                    SwitchLevel();
                }

                return;
            }

            RadialSelectResult result = _navigator.Select(node);
            if (result.Kind == RadialSelectKind.OpenedCategory)
            {
                SwitchLevel();
            }
            else if (result.Kind == RadialSelectKind.SelectedInteraction && result.Interaction != null)
            {
                InteractionSelected?.Invoke(result.Interaction);
            }
        }

        /// <summary>
        /// The verb at <paramref name="panelPosition"/>, measured from the bar's top-left corner in the overlay's own space: not
        /// through the bar's transform, which is scaled up while the row opens.
        /// </summary>
        private int VerbAt(Vector2 panelPosition)
        {
            _cells.Clear();
            for (int i = 0; i < _count; i++)
            {
                _cells.Add(_verbPool[i].Root.layout);
            }

            Vector2 local = _overlayRoot.WorldToLocal(panelPosition) - _barOrigin;
            return HeldItemMenuRules.VerbAt(local, _bar.layout.width, _cells);
        }

        private bool TryGetCell(int verb, out Rect cell)
        {
            cell = verb >= 0 && verb < _count ? _verbPool[verb].Root.layout : default;
            return cell.width > 0f;
        }

        /// <summary>
        /// Lights <paramref name="verb"/>'s container, or puts the light out off the bar, so what is lit is what a click does. It
        /// fades in on its container and slides between two, taking each one's width.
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
            if (!TryGetCell(verb, out Rect cell))
            {
                return;
            }

            Vector2 target = new(cell.x, cell.width);
            KillSlide();
            if (!wasOn)
            {
                SetSlice(target);
                return;
            }

            _slide = DOTween.To(() => _sliceSpan, SetSlice, target, SlideDuration).SetEase(Ease.OutCubic).SetUpdate(true);
        }

        /// <param name="span">The lit container's left edge in the bar (x) and its width (y).</param>
        private void SetSlice(Vector2 span)
        {
            _sliceSpan = span;
            if (_slice != null)
            {
                _slice.style.translate = new Translate(span.x, 0f);
                _slice.style.width = span.y;
            }
        }

        private void KillSlide()
        {
            _slide?.Kill();
            _slide = null;
        }

        /// <summary>
        /// Centres the bar over the slot and points the caret at its centre. Before the bar is laid out its width is a guess
        /// (every container at its narrowest); <see cref="OnBarLaidOut"/> corrects it before anything is drawn.
        /// </summary>
        private void PlaceOverSlot()
        {
            float width = _bar.layout.width;
            if (!(width > 0f))
            {
                width = (_count * (HeldItemMenuRules.CellWidth + 2f)) + 6f;
            }

            _barOrigin = HeldItemMenuRules.Place(_slot, width, _overlayRoot.layout.width);
            _menuRoot.style.left = _barOrigin.x;
            _menuRoot.style.top = _barOrigin.y;

            // Pushed in from a screen edge, the bar is off centre but the caret still points at the slot.
            float caretLeft = Mathf.Clamp(_slot.center.x - _barOrigin.x - (CaretWidth * 0.5f), 0f, Mathf.Max(0f, width - CaretWidth));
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

        /// <summary>One verb's container, a category's or Back: the radial petal's icon over name. It draws only; the view does the picking.</summary>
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

            public void Set(Sprite icon, string label)
            {
                _icon.style.backgroundImage = icon != null ? new StyleBackground(icon) : StyleKeyword.None;
                _label.text = label ?? string.Empty;
            }

            public void Clear()
            {
                _icon.style.backgroundImage = StyleKeyword.None;
                _label.text = string.Empty;
            }
        }
    }
}
