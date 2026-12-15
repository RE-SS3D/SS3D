using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions.UI;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.Shell;
using SS3D.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Controls the UI Toolkit radial interaction menu. Attaches into the shared
    /// <see cref="UiShellSubSystem"/> overlay layer instead of owning a private UIDocument.
    /// <para>
    /// A click menu: a right click opens it and it stays up, so a left click picks the verb the pointer's angle from the wheel's
    /// centre points at, wherever the pointer is (the view takes the pointer), a left click in the hub closes it, and the right
    /// button pressed again cancels it
    /// (<see cref="TryCancel"/>, from <see cref="InteractionController"/>'s right-press handler through <see cref="RadialMenuFlow"/>). The exception is a right
    /// press held past <see cref="RadialWheelRules.ClickSeconds"/>: that is the head look, which closes the menu again on release.
    /// While it is up the left button is suppressed, so a pick or a dismissal never also clicks the world.
    /// </para>
    /// <para>
    /// An item in an inventory slot (a hand, a gear or equipment well, a storage cell) gets the same menu unrolled into a row
    /// over that slot (<see cref="HeldItemMenuView"/>, owner 2026-12-14) when the open names the slot; everything above holds
    /// for it too, a click off the row closing it.
    /// </para>
    /// </summary>
    public sealed class RadialInteractionSubSystem : SubSystem
    {
        public event Action<IInteraction> OnInteractionSelected;

        [SerializeField] private StyleSheet _menuStyleSheet;
        [SerializeField] private StyleSheet _heldMenuStyleSheet;
        [SerializeField] private Sprite _missingIcon;
        [SerializeField] private int _maxPetals = 12;

        private RadialInteractionMenuView _menuView;
        private HeldItemMenuView _heldMenuView;
        private IInteractionMenuView _shownView;
        private int _opens;
        private List<IInteraction> _interactions;
        private InteractionEvent _event;
        private Hand _initialHand;
        private Item _initialHeldItem;
        private Controls.InteractionsActions _controls;
        private InputSubSystem _inputSystem;
        private IInputHandle _leftButtonSuppress;
        private bool _openedByButton;
        private float _openedAt;
        private int _openedFrame = -1;

        public float MenuHeight => RadialInteractionMenuView.MenuDiameter;

        /// <summary>The wheel (or the held item's row) is up, waiting for a pick or a dismissal.</summary>
        public bool IsOpen => _shownView != null && _shownView.IsShown;

        /// <summary>Current submenu depth (0 at root).</summary>
        public int NavigationDepth => _menuView != null ? _menuView.NavigationDepth : 0;

        /// <summary>Active submenu category label, or empty at root.</summary>
        public string CurrentCategoryLabel => _menuView != null ? _menuView.CurrentCategoryLabel : string.Empty;

        /// <summary>Nodes currently shown on the active radial wheel.</summary>
        public IReadOnlyList<RadialMenuNode> CurrentNodes => _menuView != null ? _menuView.CurrentNodes : Array.Empty<RadialMenuNode>();

        /// <summary>Activates petal <paramref name="index"/> on the open wheel (PlayMode/visual tests).</summary>
        public bool TrySelectPetalForTesting(int index) => _menuView != null && _menuView.TrySelectIndexForTesting(index);

        /// <summary>Clicks the central hub on the open wheel (PlayMode/visual tests).</summary>
        public bool TryClickHubForTesting() => _menuView != null && _menuView.TryClickHubForTesting();

        protected override void OnAwake()
        {
            base.OnAwake();

            _inputSystem = SubSystems.Get<InputSubSystem>();
            _controls = _inputSystem.Inputs.Interactions;
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();

            _controls.ViewInteractions.canceled += HandleViewReleased;
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();

            _controls.ViewInteractions.canceled -= HandleViewReleased;
        }

        /// <summary>
        /// Whether the menu's entries may still run: false with no event, or once its source or target was destroyed.
        /// </summary>
        public static bool CanRunSelection(InteractionEvent interactionEvent)
        {
            return interactionEvent != null && !interactionEvent.HasDestroyedParticipant;
        }

        /// <summary>
        /// Whether the acting hand's held item still matches the snapshot taken when the menu opened.
        /// </summary>
        public static bool IsHeldContextStillValid(Hand hand, Item expectedHeldItem)
        {
            if (hand == null)
            {
                return ReferenceEquals(expectedHeldItem, null) || expectedHeldItem != null;
            }

            Item currentHeldItem = hand.Container != null ? hand.ItemInHand : null;
            return IsHeldItemSnapshotValid(currentHeldItem, expectedHeldItem);
        }

        /// <summary>
        /// Pure comparison between the current held item and the snapshot taken when the radial opened.
        /// Explicitly rejects destroyed snapshots so Unity's overloaded <c>==</c> cannot equate a destroyed
        /// item with an empty hand's <c>null</c>.
        /// </summary>
        public static bool IsHeldItemSnapshotValid(Item currentHeldItem, Item expectedHeldItem)
        {
            if (!ReferenceEquals(expectedHeldItem, null) && expectedHeldItem == null)
            {
                return false;
            }

            return currentHeldItem == expectedHeldItem;
        }

        protected override void OnDestroyed()
        {
            ReleaseLeftButtonSuppression();
            DetachMenuView();
            base.OnDestroyed();
        }

        private void Update()
        {
            if (!IsOpen)
            {
                return;
            }

            // The target (or the held item) can despawn while the menu is open: someone else picks it up, a body is
            // gibbed, the round resets. Its entries then name and run against a destroyed object, so close instead.
            // The menu also has the pointer while it is up, so when the input contexts hand the mouse to something else
            // (typing, the escape menu) it has to go, or it would sit over that and swallow its clicks.
            if (!CanRunSelection(_event) || !IsHeldContextStillValid(_initialHand, _initialHeldItem) || !_controls.ViewInteractions.enabled)
            {
                Close();
            }
        }

        public void SetInteractions(List<IInteraction> interactions, InteractionEvent interactionEvent, Vector3 mousePosition)
        {
            _interactions = interactions;
            _event = interactionEvent;
        }

        /// <param name="slot">
        /// The inventory slot (panel space) the menu's item was right-clicked in: the row opens over it. Null opens the wheel at
        /// the pointer.
        /// </param>
        public void ShowInteractionsMenu(Rect? slot = null)
        {
            bool hasInteractions = _event != null && _interactions != null && !_interactions.IsNullOrEmpty();
            if (!hasInteractions || !EnsureMenuView())
            {
                return;
            }

            // Counted so a menu still animating its close can't reset this one's entries when it finishes (Disappear).
            _opens++;
            _shownView = slot.HasValue ? _heldMenuView : _menuView;

            // Disappear unsubscribes to avoid double-fires during close; the UiShell-backed view
            // is reused (unlike the old private UIDocument path that destroyed on hide), so each
            // show must re-bind or petal/close clicks silently no-op after the first close.
            BindMenuViewHandlers();

            // Held only while the wheel is up, and taken here so a menu that fails to open can't leave the button dead.
            _leftButtonSuppress ??= _inputSystem.SuppressBinding("<Mouse>/leftButton");

            // A right button still down is what opened it (a press on the world or on an inventory slot): its release is a click
            // that leaves the menu up, or the end of a look that takes it down. An open from a finished click (the gun's tap) has
            // no release to wait for.
            _openedByButton = _controls.ViewInteractions.IsPressed();
            _openedAt = Time.unscaledTime;
            _openedFrame = Time.frameCount;
            CaptureHeldContext(_event);

            if (slot.HasValue)
            {
                _heldMenuView.Show(_interactions, _event, slot.Value);
                return;
            }

            Vector2 screenPos = Mouse.current.position.ReadValue();
            _menuView.Show(_interactions, _event, screenPos, HeldItemIcon(_event));
        }

        /// <summary>
        /// The right button was pressed while the menu is up: closes it, so a second right click cancels what the first opened.
        /// </summary>
        /// <returns>
        /// False when there was nothing to cancel, or the menu opened this very frame (the press that opened it, seen again).
        /// </returns>
        public bool TryCancel()
        {
            if (!IsOpen || _openedFrame == Time.frameCount)
            {
                return false;
            }

            Close();
            return true;
        }

        /// <summary>Takes the menu down now, whoever has it open (the owner's body going away, the input contexts changing).</summary>
        public void Close()
        {
            ReleaseLeftButtonSuppression();
            if (IsOpen)
            {
                Disappear();
            }
        }

        private void HandleInteractionSelected(IInteraction interaction)
        {
            _shownView.InteractionSelected -= HandleInteractionSelected;
            ReleaseLeftButtonSuppression();
            // A click can land in the frame the target despawned or held item changed, before Update closes the menu.
            bool canRun = CanRunSelection(_event) && IsHeldContextStillValid(_initialHand, _initialHeldItem);
            Disappear();
            if (canRun)
            {
                OnInteractionSelected?.Invoke(interaction);
            }
        }

        private void HandleCloseRequested()
        {
            ReleaseLeftButtonSuppression();
            Disappear();
        }

        private void HandleViewReleased(InputAction.CallbackContext callbackContext)
        {
            if (!_openedByButton || !IsOpen)
            {
                return;
            }

            // Only the release that belongs to the press that opened it counts.
            _openedByButton = false;
            if (RadialWheelRules.StaysOpenOnRelease(Time.unscaledTime - _openedAt))
            {
                return;
            }

            ReleaseLeftButtonSuppression();
            Disappear();
        }

        private void ReleaseLeftButtonSuppression()
        {
            _leftButtonSuppress?.Dispose();
            _leftButtonSuppress = null;
        }

        private void Disappear()
        {
            _openedByButton = false;
            if (_shownView == null)
            {
                return;
            }

            _shownView.InteractionSelected -= HandleInteractionSelected;
            _shownView.CloseRequested -= HandleCloseRequested;

            // The wheel's close can still be animating when the row opens (or the other way round): only the menu that is
            // still the latest may clear the entries and event the next one now uses.
            int open = _opens;
            _shownView.Hide(() =>
            {
                if (open == _opens)
                {
                    ResetInteractionsMenu();
                }
            });
        }

        private void ResetInteractionsMenu()
        {
            _interactions = null;
            _event = null;
            _initialHand = null;
            _initialHeldItem = null;
        }

        private void CaptureHeldContext(InteractionEvent interactionEvent)
        {
            IInteractionSource source = interactionEvent?.Source;
            Hand hand = source as Hand;
            if (hand == null && source != null)
            {
                IInteractionSource parent = source.Source;
                while (parent != null && hand == null)
                {
                    hand = parent as Hand;
                    parent = parent.Source;
                }
            }

            _initialHand = hand;
            _initialHeldItem = hand != null
                ? (hand.Container != null ? hand.ItemInHand : null)
                : source as Item;
        }

        /// <summary>
        /// The held item, for the hub: the source's own item, or the one in the hand that is the source. Null with empty hands.
        /// </summary>
        private static Sprite HeldItemIcon(InteractionEvent interactionEvent)
        {
            IInteractionSource source = interactionEvent?.Source;
            Item item = source as Item;
            if (item == null && source is Hand hand)
            {
                item = hand.ItemInHand;
            }

            return item != null ? item.ItemSprite : null;
        }

        private bool EnsureMenuView()
        {
            if (_menuView != null)
            {
                return true;
            }

            return AttachMenuView();
        }

        private bool AttachMenuView()
        {
            if (!SubSystems.TryGet(out UiShellSubSystem uiShell) || !uiShell.TryGetLayer(UiLayer.Overlay, out VisualElement layerRoot))
            {
                Debug.LogError("RadialInteractionSubSystem could not find the UiShellSubSystem overlay layer.", this);
                return false;
            }

            // UiShellSubSystem's document is shared and outlives this surface (DontDestroyOnLoad) — register is
            // idempotent and intentionally never unregistered here; unregistering on this surface's teardown
            // would stop input queries from seeing the document while other surfaces (e.g. armed overlay) still use it.
            InputInterface.RegisterDocument(uiShell.Document);

            _menuView = new RadialInteractionMenuView(_menuStyleSheet, _missingIcon, _maxPetals);
            _menuView.Attach(layerRoot);
            _heldMenuView = new HeldItemMenuView(_heldMenuStyleSheet, _missingIcon, _maxPetals);
            _heldMenuView.Attach(layerRoot);
            return true;
        }

        /// <summary>Binds the shown menu only, so a pick on the other (still closing) can't run.</summary>
        private void BindMenuViewHandlers()
        {
            // Idempotent: safe if already bound or if Disappear already cleared them.
            UnbindMenuViewHandlers(_menuView);
            UnbindMenuViewHandlers(_heldMenuView);
            if (_shownView == null)
            {
                return;
            }

            _shownView.InteractionSelected += HandleInteractionSelected;
            _shownView.CloseRequested += HandleCloseRequested;
        }

        private void UnbindMenuViewHandlers(IInteractionMenuView view)
        {
            if (view != null)
            {
                view.InteractionSelected -= HandleInteractionSelected;
                view.CloseRequested -= HandleCloseRequested;
            }
        }

        private void DetachMenuView()
        {
            UnbindMenuViewHandlers(_menuView);
            UnbindMenuViewHandlers(_heldMenuView);
            _menuView?.Detach();
            _heldMenuView?.Detach();
            _menuView = null;
            _heldMenuView = null;
            _shownView = null;
        }
    }
}
