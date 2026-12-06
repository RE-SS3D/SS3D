using FishNet.Connection;
using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.Inputs;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Examine;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Combat;
using SS3D.Systems.Screens;
using SS3D.Systems.Selection;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Interactions;
using UnityEngine;
using UnityEngine.InputSystem;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Player-owned interaction router: input policy (Shift Search → armed → Harm combat → Help primary),
    /// intent SyncVar, world/inventory/examine RPCs, and delayed-interaction tracking.
    /// Combat Harm primary lives on sibling <see cref="CombatInteractionNetwork"/>.
    /// Discovery/dispatch/outline helpers: <see cref="InteractionDiscovery"/>,
    /// <see cref="InteractionDispatch"/>, <see cref="InteractionOutlineDriver"/>.
    /// </summary>
    public sealed partial class InteractionController : NetworkActor, IIntentProvider
    {
        private Controls.InteractionsActions _controls;
        private Controls.HotkeysActions _hotkeysControls;
        private InputAction _cancelInteractionAction;
        private InputSubSystem _inputSystem;
        private IInputHandle _gameplayHandle;

        private Camera _camera;
        private RadialInteractionSubSystem _radialView;
        private Action<IInteraction> _pendingRadialSelection;
        private ArmedInteractionSubSystem _armedSystem;
        private SelectionSubSystem _selectionSystem;

        private readonly SyncVar<IntentType> _currentIntent = new(IntentType.Help);

        private IntentType _ownerIntent = IntentType.Help;

        /// <summary>Right button with a gun in hand: a hold aims (Harm while held), a click opens the menu.</summary>
        private AimHold _aimHold;

        /// <summary>The aim hold took the owner from Help to Harm, so letting go gives Help back.</summary>
        private bool _aimRaisedIntent;

        private CombatInteractionNetwork _combatNetwork;

        private bool _armedEvaluatorSubscribed;

        private readonly InteractionOutlineDriver _outlineDriver = new();
        private readonly DelayedInteractionTracker _delayedTracker = new();

        public IntentType CurrentIntent => IsOwner ? _ownerIntent : _currentIntent.Value;

        /// <summary>The local player's controller (owning client), or null.</summary>
        public static InteractionController Local { get; private set; }

        /// <summary>
        /// Fired on the owning client when a character-examine take windup is accepted by the server.
        /// </summary>
        public event Action<CharacterExamineSlot, float> TakeFromCharacterStarted;

        /// <summary>
        /// Fired on the owning client when a character-examine take ends (complete, cancel, or reject).
        /// </summary>
        public event Action TakeFromCharacterEnded;

        /// <summary>
        /// True while the owning client is tracking an active delayed interaction (including take-from-character).
        /// </summary>
        public bool HasActiveDelayedInteraction => IsClientInitialized && _delayedTracker.HasClientActive;

        /// <summary>Owner: the hovered target has its own interaction for the held item (its outline is Available).</summary>
        public bool HoveredTargetHasInteraction => _outlineDriver.HoveredHasInteraction;

        /// <summary>Client: asked for the primary click and the Cancel key before target interactions (construction ghost).</summary>
        public static IWorldClickHandler WorldClickHandler { get; set; }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);

            if (IsOwner)
            {
                Local = this;
                SubscribeToInput();
            }
            else if (prevOwner.Equals(LocalConnection))
            {
                if (Local == this)
                {
                    Local = null;
                }

                UnsubscribeFromInput();
            }
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _currentIntent.OnChange += SyncIntent;

            // Wire inputs before camera — a missing PlayerCamera must not leave _controls null
            // (OnOwnershipClient → SubscribeToInput would cascade-NRE).
            _inputSystem = SubSystems.Get<InputSubSystem>();
            Controls controls = _inputSystem.Inputs;
            _controls = controls.Interactions;
            _hotkeysControls = controls.Hotkeys;
            _cancelInteractionAction = controls.Interactions.Get().FindAction("Cancel Interaction", throwIfNotFound: true);

            _radialView = SubSystems.Get<RadialInteractionSubSystem>();
            _armedSystem = SubSystems.Get<ArmedInteractionSubSystem>();
            _selectionSystem = SubSystems.Get<SelectionSubSystem>();

            Actor playerCamera = SubSystems.GetOrNull<CameraSubSystem>()?.PlayerCamera;
            if (playerCamera != null)
            {
                _camera = playerCamera.GetComponent<Camera>();
            }

            if (_camera == null)
            {
                _camera = Camera.main;
            }

            if (_camera == null)
            {
                Log.Error(this, "No gameplay camera resolved for InteractionController", Logs.Important);
            }

            _combatNetwork = GetComponent<CombatInteractionNetwork>();
        }

        private void Update()
        {
            if (IsServerInitialized)
            {
                RefreshServerDelayedInteractionTracking();
                TickPendingHandAction();
            }

            if (!IsOwner)
            {
                return;
            }

            // Client-side tracking for interactions that registered a ClientInteract instance.
            // Take-from-character (CreateClient => null) waits for TargetNotify / Cancel instead.
            RefreshClientDelayedInteractionTracking();
            TickAimHold();
            GetCombatNetwork()?.ContinueRangedFirePrimary(
                _controls.RunPrimary.enabled && _controls.RunPrimary.IsPressed()
                && CurrentIntent == IntentType.Harm && !_armedSystem.IsArmed
                && !IsShiftModifierHeld() && !IsDragModifierHeld() && !InputInterface.IsPointerOverInterface());
        }

        private void LateUpdate()
        {
            if (!IsOwner)
            {
                return;
            }

            // The map editor's tools pick and highlight by their own rules; a gameplay hover outline there reads as their target.
            if (_inputSystem != null && _inputSystem.IsContextPushed(InputContext.MapEditor))
            {
                _outlineDriver.Clear();
                return;
            }

            _outlineDriver.Refresh(_selectionSystem, _camera, CurrentIntent, GetActiveInteractionSource());
            RefreshHoverCursor();
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();

            if (IsOwner)
            {
                SubscribeToInput();
            }
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();

            if (IsOwner)
            {
                _outlineDriver.Clear();
                _hoverCursor.Clear();
            }

            // Not gated on IsOwner: when the session ends, ownership is already gone by the time the body is
            // torn down, but the input actions outlive it and would keep calling into the destroyed controller.
            UnsubscribeFromInput();
        }

        private void SubscribeToInput()
        {
            if (!_armedEvaluatorSubscribed && _armedSystem != null)
            {
                _armedSystem.EvaluateTarget += EvaluateArmedTarget;
                _armedEvaluatorSubscribed = true;
            }

            // OnEnabled and OnOwnershipClient can both fire for an owner; subscribe exactly once.
            if (_gameplayHandle != null)
            {
                return;
            }

            _controls.RunPrimary.performed += HandleRunPrimary;
            _controls.ViewInteractions.performed += HandleView;
            _cancelInteractionAction.performed += HandleCancelInteraction;
            _hotkeysControls.Use.performed += HandleUse;
            _gameplayHandle = _inputSystem.PushContext(InputContext.Gameplay);
        }

        private void UnsubscribeFromInput()
        {
            if (_armedEvaluatorSubscribed)
            {
                if (_armedSystem != null)
                {
                    _armedSystem.EvaluateTarget -= EvaluateArmedTarget;
                }

                _armedEvaluatorSubscribed = false;
            }

            _controls.RunPrimary.performed -= HandleRunPrimary;
            _controls.ViewInteractions.performed -= HandleView;
            _cancelInteractionAction.performed -= HandleCancelInteraction;
            _hotkeysControls.Use.performed -= HandleUse;

            // The menu stays up until it is picked from or cancelled, and it is a full-screen overlay: one left open when the
            // owner's body goes (a session ending) would sit over the main menu. Only the body that subscribed has a menu to close.
            if (_gameplayHandle != null && _radialView != null)
            {
                _radialView.Close();
            }

            _gameplayHandle?.Dispose();
            _gameplayHandle = null;
            _aimHold.Reset();
            _aimRaisedIntent = false;
        }

        protected override void OnDestroyed()
        {
            if (Local == this)
            {
                Local = null;
            }

            base.OnDestroyed();
        }

        [Client]
        private void HandleCancelInteraction(InputAction.CallbackContext callbackContext)
        {
            if (WorldClickHandler != null && WorldClickHandler.TryCancelLocal())
            {
                return;
            }

            if (!_delayedTracker.HasClientActive)
            {
                return;
            }

            int referenceId = _delayedTracker.ClientActiveReferenceId;
            ClearClientActiveInteractionTracking();
            InteractionOptimisticFeedback.CancelLocal();
            InteractionOutlineView.ClearPending();
            TakeFromCharacterEnded?.Invoke();
            CmdCancelInteraction(referenceId);
        }

        /// <summary>
        /// Runs the most prioritised interaction
        /// </summary>
        [Client]
        public void HandleRunPrimary(InputAction.CallbackContext callbackContext)
        {
            // Caps Lock is sprint; Shift is examine-only (2026-07 input scheme).
            // Read Shift from Keyboard — DetailedExamine.IsPressed can lag behind the device.
            if (IsShiftModifierHeld() && TryRunSearchOnCharacterSelection())
            {
                return;
            }

            if (InputInterface.IsPointerOverInterface())
            {
                return;
            }

            // Throw mode (R) replaces this click's interaction, in Help and Harm alike.
            if (GetCombatNetwork()?.TryRunThrowPrimary() == true)
            {
                return;
            }

            if (_armedSystem.IsArmed)
            {
                TryResolveArmedInteraction();
                return;
            }

            // Ctrl+click drags (or lets go), in Help and Harm alike.
            if (TryHandleDragClick())
            {
                return;
            }

            // Harm is combat-exclusive: ranged fire when holding a firearm, else melee swing.
            // Never fall through to Drop/Open/MI.
            if (CurrentIntent == IntentType.Harm)
            {
                CombatInteractionNetwork combat = GetCombatNetwork();
                if (combat != null && combat.TryRunRangedFirePrimary())
                {
                    return;
                }

                combat?.TryRunMeleeSwingPrimary();
                return;
            }

            // A visible construction ghost takes the click. It hides itself while the hovered target has its
            // own interaction for the held item, so what the ghost shows is what the click does.
            if (WorldClickHandler != null && WorldClickHandler.TryHandlePrimaryClick())
            {
                return;
            }

            List<InteractionEntry> viableInteractions = FilterRadialInteractions(
                GetViableInteractionsFromSelection(out InteractionEvent interactionEvent));

            // Menu-only interactions (crumpling paper) never run on a plain click.
            int defaultIndex = InteractionPipeline.DefaultIndex(viableInteractions);
            if (defaultIndex < 0)
            {
                return;
            }

            InteractionEntry interaction = viableInteractions[defaultIndex];
            interactionEvent.Target = interaction.Target ?? ResolveFallbackTarget(interactionEvent, interaction);

            Log.Information(this, "Running interaction {interactionId} on target {target}", Logs.Generic, interaction.Id.GenericName, interaction.Target);
            if (!TryGetNetworkTargetForDispatch(interaction, interactionEvent, out NetworkObject networkTarget))
            {
                return;
            }

            if (!BeginOwnerInteraction(interaction.Interaction, interactionEvent))
            {
                return;
            }

            InteractionOptimisticFeedback.TryBeginDelayed(interaction.Interaction, interactionEvent);
            InteractionOutlineView.TryBeginPending(interaction.Interaction, interactionEvent);
            SendRunInteraction(networkTarget, interactionEvent.Point, interaction.Id.GenericName, interaction.Id.TargetComponentIndex);
        }

        /// <summary>
        /// Shift+Click shortcut for <see cref="SearchInteraction"/> — same Discover/RPC path as the radial petal.
        /// </summary>
        [Client]
        private bool TryRunSearchOnCharacterSelection()
        {
            if (_selectionSystem == null)
            {
                SubSystems.TryGet(out _selectionSystem);
            }

            if (!CharacterExamineTargetUtility.TryResolveFromSelectable(
                    _selectionSystem?.GetCurrentSelectable(),
                    out _,
                    out HumanInventory victimInventory))
            {
                return false;
            }

            HumanInventory selfInventory = GetComponent<HumanInventory>();
            if (selfInventory == null)
            {
                selfInventory = GetComponentInChildren<HumanInventory>();
            }

            if (!CharacterLootUtility.IsOtherCharacter(selfInventory, victimInventory))
            {
                return false;
            }

            return TryRunViableEntryByName(SearchInteraction.GenericName);
        }

        /// <summary>
        /// Ctrl+Click (<see cref="DragRules.ClassifyClick"/>): drags what is under the cursor through the same
        /// Discover/RPC path as the radial petal, or lets go of what this body already drags, wherever the cursor is. With
        /// nothing draggable under it the click does nothing, rather than falling through to a pickup or an attack.
        /// Returns whether the click was a drag click.
        /// </summary>
        [Client]
        private bool TryHandleDragClick()
        {
            bool modifierHeld = IsDragModifierHeld();
            HumanoidLivingController body = GetComponentInParent<HumanoidLivingController>();
            bool dragging = body != null && body.IsDragging;
            InteractionEntry entry = default;
            InteractionEvent interactionEvent = null;
            bool offered = modifierHeld && !dragging
                && TryFindViableEntry(DragInteraction.GenericName, out entry, out interactionEvent);

            switch (DragRules.ClassifyClick(modifierHeld, dragging, offered))
            {
                case DragClick.NotADragClick:
                    return false;
                case DragClick.Release:
                    body.CmdReleaseDrag();
                    return true;
                case DragClick.Start:
                    TryRunEntry(entry, interactionEvent);
                    return true;
                default:
                    return true;
            }
        }

        /// <summary>Runs the viable entry named <paramref name="genericName"/> under the cursor, if there is one.</summary>
        [Client]
        private bool TryRunViableEntryByName(string genericName) =>
            TryFindViableEntry(genericName, out InteractionEntry entry, out InteractionEvent interactionEvent)
            && TryRunEntry(entry, interactionEvent);

        /// <summary>The viable interaction named <paramref name="genericName"/> on the selection under the cursor.</summary>
        [Client]
        private bool TryFindViableEntry(string genericName, out InteractionEntry entry, out InteractionEvent interactionEvent)
        {
            if (_selectionSystem == null)
            {
                SubSystems.TryGet(out _selectionSystem);
            }

            List<InteractionEntry> viableInteractions = FilterRadialInteractions(
                GetViableInteractionsFromSelection(out interactionEvent));

            for (int i = 0; i < viableInteractions.Count; i++)
            {
                if (viableInteractions[i].Interaction?.GetGenericName() == genericName)
                {
                    entry = viableInteractions[i];
                    return true;
                }
            }

            entry = default;
            return false;
        }

        /// <summary>Sends <paramref name="entry"/> to the server the way a click does.</summary>
        [Client]
        private bool TryRunEntry(InteractionEntry entry, InteractionEvent interactionEvent)
        {
            interactionEvent.Target = entry.Target ?? ResolveFallbackTarget(interactionEvent, entry);
            if (!TryGetNetworkTargetForDispatch(entry, interactionEvent, out NetworkObject networkTarget))
            {
                return false;
            }

            if (!BeginOwnerInteraction(entry.Interaction, interactionEvent))
            {
                return false;
            }

            InteractionOptimisticFeedback.TryBeginDelayed(entry.Interaction, interactionEvent);
            InteractionOutlineView.TryBeginPending(entry.Interaction, interactionEvent);
            SendRunInteraction(networkTarget, interactionEvent.Point, entry.Id.GenericName, entry.Id.TargetComponentIndex);
            return true;
        }

        /// <summary>The drag modifier (Ctrl, either side) is down. Read from the keyboard, as Shift is: a modifier, not a rebindable action.</summary>
        private static bool IsDragModifierHeld()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.ctrlKey.isPressed;
        }

        private bool IsShiftModifierHeld()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null
                && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed))
            {
                return true;
            }

            // Caps Lock is sprint; Shift is examine-only after the 2026-07 input scheme pass.
            return _inputSystem != null && _inputSystem.DetailedExamine.IsPressed();
        }

        /// <summary>
        /// Starts a delayed take of the item in <paramref name="slot"/> from <paramref name="victim"/>
        /// into the active hand. Paperdoll slots are not Discover targets — this bypasses
        /// <see cref="CmdRunInteraction"/> name resolution.
        /// </summary>
        [Client]
        public void RequestTakeFromCharacter(HumanInventory victim, CharacterExamineSlot slot)
        {
            if (!IsOwner || victim == null || victim.NetworkObject == null)
            {
                return;
            }

            CmdStartTakeFromCharacter(victim.NetworkObject, (byte)slot);
        }

        /// <summary>
        /// Cancels the active delayed interaction (take windup, CPR, etc.) — same path as the Cancel key.
        /// </summary>
        [Client]
        public void CancelActiveDelayedInteraction()
        {
            if (!_delayedTracker.HasClientActive)
            {
                return;
            }

            int referenceId = _delayedTracker.ClientActiveReferenceId;
            ClearClientActiveInteractionTracking();
            InteractionOptimisticFeedback.CancelLocal();
            InteractionOutlineView.ClearPending();
            TakeFromCharacterEnded?.Invoke();
            CmdCancelInteraction(referenceId);
        }

        [AuthorityCheck(AuthorityKind.Revalidated)]
        [ServerRpc(RequireOwnership = true)]
        private void CmdStartTakeFromCharacter(NetworkObject victimObject, byte slotByte)
        {
            if (victimObject == null
                || !Enum.IsDefined(typeof(CharacterExamineSlot), (int)slotByte))
            {
                TargetRejectTakeFromCharacter(Owner);
                return;
            }

            CharacterExamineSlot slot = (CharacterExamineSlot)slotByte;
            Hands hands = GetComponent<Hands>();
            Hand hand = hands?.SelectedHand;
            if (hand == null)
            {
                TargetRejectTakeFromCharacter(Owner);
                return;
            }

            HumanInventory victimInventory = victimObject.GetComponent<HumanInventory>();
            if (victimInventory == null)
            {
                victimInventory = victimObject.GetComponentInChildren<HumanInventory>();
            }

            HumanInventory takerInventory = GetComponent<HumanInventory>();
            if (takerInventory == null)
            {
                takerInventory = GetComponentInChildren<HumanInventory>();
            }

            if (victimInventory == null
                || !CharacterLootUtility.IsOtherCharacter(takerInventory, victimInventory)
                || !CharacterExamineContentBuilder.TryGetItemInSlot(victimInventory, slot, out Item item))
            {
                TargetRejectTakeFromCharacter(Owner);
                return;
            }

            // Anyone in reach (inventory-storage.md §9); an alert victim takes longer and is warned.
            bool incapacitated = CharacterLootUtility.IsLootable(victimInventory);
            bool blind = !incapacitated && CharacterExamineContentBuilder.IsHiddenWhileAlert(slot);
            Vector3 point = victimInventory.transform.position;
            InteractionEvent interactionEvent = new(hand, item, point, Vector3.up);
            TakeFromCharacterInteraction interaction = new(
                victimInventory, slot, item, CharacterLootUtility.TakeSeconds(incapacitated, blind));

            if (!interaction.CanInteract(interactionEvent) || !hand.CanExecuteInteraction(interaction))
            {
                TargetRejectTakeFromCharacter(Owner);
                return;
            }

            InteractionReference reference = hand.Interact(interactionEvent, interaction);
            TrackActiveInteraction(hand, reference, interaction);
            TargetTakeFromCharacterStarted(Owner, (byte)slot, interaction.DelaySeconds, reference.Id);
            TakeFromCharacterWarning.ServerWarn(NetworkObject, victimInventory, blind, item);
        }

        [TargetRpc]
        private void TargetTakeFromCharacterStarted(
            NetworkConnection connection,
            byte slotByte,
            float delaySeconds,
            int referenceId)
        {
            Hands hands = GetComponent<Hands>();
            Hand hand = hands?.SelectedHand;
            if (hand == null)
            {
                return;
            }

            _delayedTracker.SetClientActive(hand, referenceId);
            TakeFromCharacterStarted?.Invoke((CharacterExamineSlot)slotByte, delaySeconds);
        }

        [TargetRpc]
        private void TargetRejectTakeFromCharacter(NetworkConnection connection)
        {
            ClearClientActiveInteractionTracking();
            TakeFromCharacterEnded?.Invoke();
        }

        [Client]
        public void RequestToggleIntent()
        {
            // The player's own choice outlives an aim hold: letting go of the button no longer gives Help back.
            _aimRaisedIntent = false;
            SetOwnerIntent(_ownerIntent == IntentType.Harm ? IntentType.Help : IntentType.Harm);
        }

        [Client]
        private void SetOwnerIntent(IntentType intent)
        {
            if (_ownerIntent == intent)
            {
                return;
            }

            _ownerIntent = intent;
            CmdSetIntent(intent);
            ApplyCombatModeForIntent(intent);
        }

        /// <summary>
        /// Right button with a wielded gun: held, it aims by taking Harm intent for as long as it stays down (the stance, the
        /// reticle and the server's fire gate all follow intent); clicked, it opens the menu as without a gun.
        /// </summary>
        [Client]
        private void TickAimHold()
        {
            if (!_aimHold.IsPending && !_aimHold.IsAiming)
            {
                return;
            }

            bool enabled = _controls.ViewInteractions.enabled;
            bool down = enabled && _controls.ViewInteractions.IsPressed();
            bool mayAim = AimHold.MayAim(GetComponent<Hands>(), GetCombatNetwork());
            switch (_aimHold.Tick(down, mayAim, Time.unscaledTime))
            {
                case AimHoldEvent.Begin:
                    _aimRaisedIntent = _ownerIntent != IntentType.Harm;
                    SetOwnerIntent(IntentType.Harm);
                    break;
                case AimHoldEvent.End:
                    if (_aimRaisedIntent && _ownerIntent == IntentType.Harm)
                    {
                        SetOwnerIntent(IntentType.Help);
                    }

                    _aimRaisedIntent = false;
                    break;
                case AimHoldEvent.Tap:
                    if (enabled && !InputInterface.IsPointerOverInterface())
                    {
                        OpenInteractionMenu();
                    }

                    break;
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();

            if (IsOwner)
            {
                _ownerIntent = _currentIntent.Value;
                ApplyCombatModeForIntent(_ownerIntent);
            }
        }

        private void SyncIntent(IntentType oldValue, IntentType newValue, bool asServer)
        {
            if (IsOwner)
            {
                _ownerIntent = newValue;
                ApplyCombatModeForIntent(newValue);
            }
        }

        /// <summary>
        /// Harm always enters combat stance; Help returns to peaceful. Owner-driven Cmd.
        /// </summary>
        [Client]
        private void ApplyCombatModeForIntent(IntentType intent)
        {
            if (!IsOwner)
            {
                return;
            }

            if (!TryGetComponent(out HumanoidBodyStateMachine body))
            {
                return;
            }

            if (intent == IntentType.Harm)
            {
                HumanoidCombatMode stance = HumanoidCombatMode.Melee;
                if (TryGetComponent(out HumanoidBodyStateBridge bridge))
                {
                    stance = bridge.ResolveCombatStance();
                }

                if (body.CombatMode != stance)
                {
                    body.CmdSetCombatMode(stance);
                }
            }
            else if (body.CombatMode.IsCombat())
            {
                body.CmdSetCombatMode(HumanoidCombatMode.Peaceful);
            }
        }

        [Client]
        private void HandleView(InputAction.CallbackContext callbackContext)
        {
            if (_armedSystem.IsArmed)
            {
                _armedSystem.Cancel();
                return;
            }

            // The menu is a click menu, like the armed cursor: the right button pressed again takes it down. This comes before
            // the over-the-interface check, since the open menu covers the screen.
            if (_radialView != null && _radialView.TryCancel())
            {
                return;
            }

            if (InputInterface.IsPointerOverInterface())
            {
                return;
            }

            // A wielded gun decides between a click (the menu, on release) and a hold (aim) in TickAimHold.
            if (AimHold.MayAim(GetComponent<Hands>(), GetCombatNetwork()))
            {
                _aimHold.Press(Time.unscaledTime);
                return;
            }

            OpenInteractionMenu();
        }

        [Client]
        private void OpenInteractionMenu()
        {
            List<InteractionEntry> viableInteractions = FilterRadialInteractions(
                GetViableInteractionsFromSelection(out InteractionEvent interactionEvent));

            ViewTargetInteractions(viableInteractions, interactionEvent);
        }

        [Client]
        private void HandleUse(InputAction.CallbackContext callbackContext) => UseHeldItem();

        /// <summary>
        /// One pending radial selection at a time. A menu closed without a pick leaves its handler subscribed; drop it
        /// before the next menu so a later pick can't also run against the old menu's entries.
        /// </summary>
        [Client]
        private void SubscribeRadialSelection(Action<IInteraction> handler)
        {
            if (_pendingRadialSelection != null)
            {
                _radialView.OnInteractionSelected -= _pendingRadialSelection;
            }

            _pendingRadialSelection = handler;
            _radialView.OnInteractionSelected += handler;
        }

        /// <summary>
        /// The Use key (E): activates the item in the selected hand, running its highest-priority in-hand
        /// interaction (arm a minibomb, call down a bomb beacon, honk). Reload takes priority for firearms
        /// (including two-hand rifles still wielded while the off-hand is selected).
        /// </summary>
        /// <remarks>
        /// The source must be the selected <see cref="Hand"/>: the body root is not an interaction source, and
        /// passing it made <see cref="InteractInHand"/> return without doing anything, so Use never activated
        /// a held item.
        /// </remarks>
        [Client]
        public void UseHeldItem() => TryUseHeldItem();

        /// <summary>
        /// <see cref="UseHeldItem"/> that reports whether anything ran: false when the selected hand is empty or its item
        /// has no in-hand interaction (a bag, say, which the HUD then opens instead).
        /// </summary>
        [Client]
        public bool TryUseHeldItem()
        {
            if (GetCombatNetwork()?.TryRunRangedReloadPrimary() == true)
            {
                return true;
            }

            Hand hand = GetComponent<Hands>()?.SelectedHand;
            Item item = hand != null ? hand.ItemInHand : null;
            // Target-bound entries only: the source's own verbs are Drop (never a "use") and Reload (handled above).
            bool leaving = item != null && TryGetComponent(out HumanInventory inventory) && inventory.Pending.Destination(item) != null;
            return item != null && !leaving && InteractInHand(item.gameObject, hand.gameObject, includeSourceOnly: false);
        }

        /// <summary>
        /// Right-click on an inventory slot (HUD well or storage panel): the radial menu for that item, with the selected
        /// hand as source, the same as right-clicking it in the world. For the held item this is its in-hand menu
        /// (Drop included); for anything else only target-bound entries show, so the menu never offers the held item's
        /// own verbs (Drop) as if they were the clicked item's.
        /// </summary>
        [Client]
        public void ShowInventoryItemInteractions(Item item)
        {
            Hand hand = GetComponent<Hands>()?.SelectedHand;
            if (item == null || hand == null || _radialView == null)
            {
                return;
            }

            InteractInHand(item.gameObject, hand.gameObject, showMenu: true, includeSourceOnly: hand.ItemInHand == item);
        }

        /// <summary>
        /// Gets and opens the menu for a target's interactions
        /// </summary>
        /// <param name="viableInteractions"></param>
        /// <param name="interactionEvent"></param>
        [Client]
        private void ViewTargetInteractions(List<InteractionEntry> viableInteractions, InteractionEvent interactionEvent)
        {
            List<IInteraction> interactions = viableInteractions.Select(entry => entry.Interaction).ToList();

            if (interactions.Count <= 0) { return; }

            void handleInteractionSelected(IInteraction interaction)
            {
                _radialView.OnInteractionSelected -= handleInteractionSelected;

                if (!TryRouteRadialInteraction(interaction, interactionEvent, out _))
                {
                    return;
                }

                InteractionEntry entry = viableInteractions.Find(e => e.Interaction == interaction);
                if (entry.Interaction == null)
                {
                    return;
                }

                interactionEvent.Target = entry.Target ?? ResolveFallbackTarget(interactionEvent, entry);

                if (!TryGetNetworkTargetForDispatch(entry, interactionEvent, out NetworkObject networkTarget))
                {
                    return;
                }

                if (!BeginOwnerInteraction(entry.Interaction, interactionEvent))
                {
                    return;
                }

                InteractionOptimisticFeedback.TryBeginDelayed(entry.Interaction, interactionEvent);
                InteractionOutlineView.TryBeginPending(entry.Interaction, interactionEvent);
                SendRunInteraction(networkTarget, interactionEvent.Point, entry.Id.GenericName, entry.Id.TargetComponentIndex);
            }

            _radialView.SetInteractions(interactions, interactionEvent, Mouse.current.position.ReadValue());
            SubscribeRadialSelection(handleInteractionSelected);
            _radialView.ShowInteractionsMenu();
        }

        /// <summary>
        /// Performs an in-hand interaction
        /// </summary>
        /// <param name="target">The target clicked on</param>
        /// <param name="source">The current selected item or the hands</param>
        /// <param name="showMenu">If a selection menu should be shown</param>
        /// <param name="includeSourceOnly">Keep the source's own verbs (Drop) in the list; off for items not in the source hand.</param>
        /// <returns>True when an interaction ran or a menu opened.</returns>
        [Client]
        public bool InteractInHand(GameObject target, GameObject sourceObject, bool showMenu = false, bool includeSourceOnly = true)
        {
            if (!sourceObject.TryGetComponent(out IInteractionSource source))
            {
                return false;
            }

            InteractionEvent interactionEvent = new(source, null, source.GameObject.transform.position, Vector3.up);

            List<IInteractionTarget> targets = GetTargetsFromGameObject(source, target);
            List<InteractionEntry> entries = InteractionPipeline.GetViableInteractions(source, targets, interactionEvent, CurrentIntent);
            if (!includeSourceOnly)
            {
                entries = entries.Where(entry => entry.Target != null).ToList();
            }

            if (showMenu)
            {
                entries = FilterRadialInteractions(entries);
            }

            if (entries.Count < 1)
            {
                return false;
            }

            interactionEvent.Target = entries[0].Target;
            List<IInteraction> interactions = entries.Select(entry => entry.Interaction).ToList();

            if (showMenu && interactions.Count > 0)
            {
                // The view keeps the wheel on screen (RadialInteractionMenuView.PositionAt).
                Vector3 mousePosition = Mouse.current.position.ReadValue();

                // Same click menu as the world radial (ViewTargetInteractions): a left click picks a verb.
                _radialView.SetInteractions(interactions, interactionEvent, mousePosition);

                void handleInteractionSelected(IInteraction interaction)
                {
                    _radialView.OnInteractionSelected -= handleInteractionSelected;

                    if (!TryRouteRadialInteraction(interaction, interactionEvent, out _))
                    {
                        return;
                    }

                    InteractionEntry entry = entries.Find(x => x.Interaction == interaction);
                    if (entry.Interaction == null)
                    {
                        return;
                    }

                    interactionEvent.Target = entry.Target;
                    if (!BeginOwnerInteraction(entry.Interaction, interactionEvent))
                    {
                        return;
                    }

                    InteractionOptimisticFeedback.TryBeginDelayed(entry.Interaction, interactionEvent);
                    InteractionOutlineView.TryBeginPending(entry.Interaction, interactionEvent);
                    CmdRunInventoryInteraction(target, sourceObject, entry.Id.GenericName, entry.Id.TargetComponentIndex);
                }

                SubscribeRadialSelection(handleInteractionSelected);
                _radialView.ShowInteractionsMenu();
            }
            else
            {
                // Menu-only interactions (crumpling paper) never run on a plain click.
                int defaultIndex = InteractionPipeline.DefaultIndex(entries);
                if (defaultIndex < 0)
                {
                    return false;
                }

                InteractionEntry firstEntry = entries[defaultIndex];
                interactionEvent.Target = firstEntry.Target;
                if (!BeginOwnerInteraction(firstEntry.Interaction, interactionEvent))
                {
                    return false;
                }

                InteractionOptimisticFeedback.TryBeginDelayed(firstEntry.Interaction, interactionEvent);
                InteractionOutlineView.TryBeginPending(firstEntry.Interaction, interactionEvent);
                CmdRunInventoryInteraction(target, sourceObject, firstEntry.Id.GenericName, firstEntry.Id.TargetComponentIndex);
            }

            return true;
        }

        [ServerRpc]
        private void CmdSetIntent(IntentType intent)
        {
            _currentIntent.Value = intent;
        }

        [Client]
        private bool TryRouteRadialInteraction(IInteraction interaction, InteractionEvent interactionEvent, out string interactionName)
        {
            interactionName = interaction.GetName(interactionEvent);
            InteractionTier tier = interaction.GetInteractionTier(interactionEvent);

            if (tier == InteractionTier.Instant)
            {
                return true;
            }

            _armedSystem.Arm(interaction, interactionEvent, tier, interactionName);
            return false;
        }

        [Client]
        private ArmedTargetEvaluation EvaluateArmedTarget(Selectable selectable)
        {
            if (!_armedSystem.IsArmed)
            {
                return ArmedTargetEvaluation.None;
            }

            ArmedInteractionState state = _armedSystem.CurrentState;
            if (!TryBuildArmedTargetEvent(selectable, state.OriginEvent, out InteractionEvent targetEvent))
            {
                return ArmedTargetEvaluation.None;
            }

            bool isValid = ValidateArmedTarget(state, targetEvent);
            return new ArmedTargetEvaluation(true, isValid);
        }

        [Client]
        private bool TryResolveArmedInteraction()
        {
            ArmedInteractionState state = _armedSystem.CurrentState;
            if (state == null)
            {
                return false;
            }

            if (!_selectionSystem.TryGetCurrentSelectable(out Selectable selectable))
            {
                return false;
            }

            if (!TryBuildArmedTargetEvent(selectable, state.OriginEvent, out InteractionEvent targetEvent))
            {
                return false;
            }

            if (!ValidateArmedTarget(state, targetEvent))
            {
                return false;
            }

            List<InteractionEntry> viableInteractions = GetViableInteractionsFromTarget(
                selectable.gameObject,
                targetEvent.HasPoint,
                targetEvent.Point,
                targetEvent.Normal,
                out _);

            string genericName = state.Interaction.GetGenericName();
            InteractionEntry entry = viableInteractions.Find(e => e.Interaction.GetGenericName() == genericName);
            if (entry.Interaction == null)
            {
                return false;
            }

            targetEvent.Target = entry.Target;

            if (!TryGetNetworkTarget(targetEvent, out NetworkObject networkTarget))
            {
                return false;
            }

            if (!BeginOwnerInteraction(entry.Interaction, targetEvent))
            {
                return false;
            }

            InteractionOptimisticFeedback.TryBeginDelayed(entry.Interaction, targetEvent);
            InteractionOutlineView.TryBeginPending(entry.Interaction, targetEvent);
            _armedSystem.Cancel();
            SendRunInteraction(networkTarget, targetEvent.Point, entry.Id.GenericName, entry.Id.TargetComponentIndex);
            return true;
        }

        [Client]
        private bool TryBuildArmedTargetEvent(Selectable selectable, InteractionEvent originEvent, out InteractionEvent targetEvent)
        {
            targetEvent = null;

            if (selectable == null || originEvent == null)
            {
                return false;
            }

            IInteractionSource source = originEvent.Source;
            if (!SelectionTargetUtility.TryResolveInteractionPoint(_camera, selectable, out Vector3 point, out Vector3 normal))
            {
                point = selectable.transform.position;
                normal = Vector3.up;
            }

            List<IInteractionTarget> targets = GetTargetsFromGameObject(source, selectable.gameObject);
            if (targets.Count < 1)
            {
                return false;
            }

            targetEvent = new InteractionEvent(source, targets[0], point, normal);
            return true;
        }

        [Client]
        private static bool ValidateArmedTarget(ArmedInteractionState state, InteractionEvent targetEvent)
        {
            if (state.Interaction is ITargetedInteraction targeted)
            {
                return targeted.CanTarget(state.OriginEvent, targetEvent);
            }

            return state.Interaction.CanInteract(targetEvent);
        }

#if UNITY_EDITOR
        /// <summary>
        /// Automation only: picks <paramref name="genericName"/> from the active hand's interactions on
        /// <paramref name="target"/> at <paramref name="point"/> under <paramref name="intent"/>, then sends it
        /// through the same server RPC as a click, so the server revalidates range, intent and gameplay gates.
        /// Returns why it could not be sent, or null.
        /// </summary>
        [Client]
        public string RunInteractionForTesting(GameObject target, Vector3 point, string genericName, IntentType intent)
        {
            if (_ownerIntent != intent)
            {
                RequestToggleIntent();
            }

            List<InteractionEntry> viable = GetViableInteractionsFromTarget(target, true, point, Vector3.up, out InteractionEvent interactionEvent);
            InteractionEntry entry = viable.Find(e => e.Interaction.GetGenericName() == genericName);
            if (entry.Interaction == null)
            {
                return $"No viable '{genericName}' on {target.name}; viable: "
                    + string.Join(", ", viable.Select(e => e.Interaction.GetGenericName()));
            }

            interactionEvent.Target = entry.Target;
            if (!TryGetNetworkTarget(interactionEvent, out NetworkObject networkTarget))
            {
                return $"'{genericName}' target on {target.name} has no NetworkObject";
            }

            if (!BeginOwnerInteraction(entry.Interaction, interactionEvent))
            {
                return $"'{genericName}' dropped: a hand action is still in flight";
            }

            SendRunInteraction(networkTarget, point, entry.Id.GenericName, entry.Id.TargetComponentIndex);
            return null;
        }
#endif

        /// <summary>Client: <see cref="CmdRunInteraction"/> with this client's eye, which the server only logs (P1.9).</summary>
        [Client]
        private void SendRunInteraction(NetworkObject target, Vector3 point, string genericName, int targetComponentIndex) =>
            CmdRunInteraction(target, point, genericName, targetComponentIndex, EyePosition());

        /// <summary>The body's eye on this peer: <see cref="Entity.ViewPoint"/>, else the root.</summary>
        private Vector3 EyePosition()
        {
            Entity entity = GetComponent<Entity>();
            return entity != null && entity.ViewPoint != null ? entity.ViewPoint.transform.position : transform.position;
        }

        /// <summary>
        /// Runs an interaction (chosen on the client) on the server. For reasons of serialization and security, some code is re-run.
        /// <paramref name="clientEye"/> is diagnostics only: the server never acts on it (tech-debt P1.9, #192).
        /// </summary>
        [AuthorityCheck(AuthorityKind.Revalidated)]
        [ServerRpc]
        private void CmdRunInteraction(NetworkObject target, Vector3 point, string genericName, int targetComponentIndex, Vector3 clientEye)
        {
            if (!RpcInput.IsInStation(point))
            {
                TargetRejectInteraction(Owner);
                return;
            }

            if (!TryValidateInteractionTarget(target, out GameObject targetGameObject))
            {
                return;
            }

            List<InteractionEntry> viableInteractions = GetViableInteractionsFromTarget(targetGameObject, point, out InteractionEvent interactionEvent);
            InteractionIdentifier id = new(genericName, targetComponentIndex);

            if (!TryResolveDispatchedInteraction(viableInteractions, id, out InteractionEntry interaction))
            {
                LogRevalidationFailure(targetGameObject, point, id, clientEye);
                TargetRejectInteraction(Owner);
                return;
            }

            if (!TryValidateGameplayGates(interaction.Interaction, interactionEvent))
            {
                Log.Warning(this, "Rejected interaction {genericName} due to gameplay gates", Logs.Generic, genericName);
                TargetRejectInteraction(Owner);
                return;
            }

            interactionEvent.Target = interaction.Target;

            bool accepted = ServerRunWithAnimation(interaction.Interaction, interactionEvent, () =>
            {
                InteractionReference reference = interactionEvent.Source.Interact(interactionEvent, interaction.Interaction);
                TrackActiveInteraction(interactionEvent.Source, reference, interaction.Interaction);
                if (Owner.IsValid)
                {
                    TargetExecuteClientInteraction(Owner, target, point, genericName, targetComponentIndex, reference.Id);
                }
            });
            if (!accepted)
            {
                TargetRejectInteraction(Owner);
            }
        }

        /// <summary>
        /// Confirms an interaction issued by a client. Sent to the owner only.
        /// </summary>
        [TargetRpc(RunLocally = true)]
        private void TargetExecuteClientInteraction(NetworkConnection conn, NetworkObject target, Vector3 point, string genericName, int targetComponentIndex, int referenceId)
        {
            if (!IsOwner)
            {
                return;
            }

            try
            {
                if (!TryValidateInteractionTarget(target, out GameObject targetGameObject))
                {
                    return;
                }

                List<InteractionEntry> viableInteractions = GetViableInteractionsFromTarget(targetGameObject, point, out InteractionEvent interactionEvent);
                InteractionIdentifier id = new(genericName, targetComponentIndex);

                if (!TryResolveDispatchedInteraction(viableInteractions, id, out InteractionEntry interaction))
                {
                    Log.Warning(this, "Observer failed to resolve interaction {genericName} at target index {targetIndex}",
                        Logs.Generic, genericName, targetComponentIndex);

                    return;
                }

                interactionEvent.Target = interaction.Target;
                interactionEvent.Source.ClientInteract(interactionEvent, interaction.Interaction, new InteractionReference(referenceId));
                _delayedTracker.SetClientActive(interactionEvent.Source, referenceId);
            }
            finally
            {
                InteractionOutlineView.ClearPending();
            }
        }

        /// <summary>
        /// Gets all possible interactions from the shader selection pick on the client.
        /// </summary>
        [Client]
        private List<InteractionEntry> GetViableInteractionsFromSelection(out InteractionEvent interactionEvent)
        {
            return InteractionDiscovery.GetViableInteractionsFromSelection(
                GetActiveInteractionSource(),
                _selectionSystem.GetCurrentSelectable(),
                _camera,
                CurrentIntent,
                out interactionEvent);
        }

        /// <summary>
        /// Gets all possible interactions for a resolved target object and interaction point.
        /// </summary>
        [ServerOrClient]
        private List<InteractionEntry> GetViableInteractionsFromTarget(
            GameObject targetGameObject,
            bool hasPoint,
            Vector3 point,
            Vector3 normal,
            out InteractionEvent interactionEvent)
        {
            return InteractionDiscovery.GetViableInteractionsFromTarget(
                GetActiveInteractionSource(),
                targetGameObject,
                hasPoint,
                point,
                normal,
                CurrentIntent,
                out interactionEvent);
        }

        /// <summary>
        /// Resolves a client-dispatched interaction. Exact <see cref="InteractionIdentifier"/> match first;
        /// falls back to generic name when the client hovered a child Selectable (body part) but the RPC
        /// revalidates against the parent NetworkObject root (different target-component indices).
        /// </summary>
        /// <summary>
        /// Server diagnostics for #192 (tech-debt P1.9 step 1): why the server's copy of the body refused an interaction
        /// the client offered. Logs the failing check, and for Drop how far the eye's line of sight missed the clicked
        /// point and how far the server's eye is from the client's. Changes nothing.
        /// </summary>
        [Server]
        private void LogRevalidationFailure(GameObject targetGameObject, Vector3 point, InteractionIdentifier id, Vector3 clientEye)
        {
            InteractionPipeline.ViabilityFailure reason = InteractionPipeline.ViabilityFailure.NoSuchInteraction;
            IInteractionSource source = GetActiveInteractionSource();
            if (source != null)
            {
                List<IInteractionTarget> targets = InteractionDiscovery.GetTargetsFromGameObject(source, targetGameObject);
                InteractionEvent interactionEvent = new(source, targets.Count > 0 ? targets[0] : null, point, Vector3.zero);
                List<InteractionEntry> discovered = InteractionPipeline.Discover(source, targets, interactionEvent);
                reason = InteractionPipeline.ExplainNotViable(source, discovered, interactionEvent, CurrentIntent, id);
            }

            InteractionRefusalLog.Write(this, Owner, targetGameObject, point, id, reason, EyePosition(), clientEye);
        }

        private static bool TryResolveDispatchedInteraction(
            List<InteractionEntry> viableInteractions,
            InteractionIdentifier id,
            out InteractionEntry interaction)
        {
            return InteractionDispatch.TryResolveDispatchedInteraction(viableInteractions, id, out interaction);
        }

        /// <summary>
        /// RPC path: point was chosen on the client and sent over the wire (always treated as resolved).
        /// </summary>
        [ServerOrClient]
        private List<InteractionEntry> GetViableInteractionsFromTarget(GameObject targetGameObject, Vector3 point, out InteractionEvent interactionEvent)
        {
            return InteractionDiscovery.GetViableInteractionsFromTarget(
                GetActiveInteractionSource(),
                targetGameObject,
                point,
                CurrentIntent,
                out interactionEvent);
        }

        [Client]
        private static bool TryGetNetworkTarget(InteractionEvent interactionEvent, out NetworkObject networkObject)
        {
            return InteractionDispatch.TryGetNetworkTarget(interactionEvent, out networkObject);
        }

        [Client]
        private bool TryGetNetworkTargetForDispatch(
            InteractionEntry entry,
            InteractionEvent interactionEvent,
            out NetworkObject networkObject)
        {
            return InteractionDispatch.TryGetNetworkTargetForDispatch(
                entry,
                interactionEvent,
                _selectionSystem.GetCurrentSelectable(),
                out networkObject);
        }

        [Client]
        private static bool TryGetNetworkObject(IInteractionTarget target, out NetworkObject networkObject)
        {
            return InteractionDispatch.TryGetNetworkObject(target, out networkObject);
        }

        [Client]
        private IInteractionTarget ResolveFallbackTarget(InteractionEvent interactionEvent, InteractionEntry entry)
        {
            return InteractionDispatch.ResolveFallbackTarget(
                interactionEvent,
                entry,
                _selectionSystem.GetCurrentSelectable(),
                GetActiveInteractionSource());
        }

        [Client]
        private static List<InteractionEntry> FilterRadialInteractions(List<InteractionEntry> interactions)
        {
            return InteractionDispatch.FilterRadialInteractions(interactions);
        }

        [ServerOrClient]
        private static bool TryValidateInteractionTarget(NetworkObject target, out GameObject targetGameObject)
        {
            return InteractionDispatch.TryValidateInteractionTarget(target, out targetGameObject);
        }

        private void ClearInteractionOutline()
        {
            _outlineDriver.Clear();
        }

        /// <summary>
        /// Gets all valid interaction targets from a game object
        /// </summary>
        [ServerOrClient]
        private List<IInteractionTarget> GetTargetsFromGameObject(IInteractionSource source, GameObject targetGameObject)
        {
            return InteractionDiscovery.GetTargetsFromGameObject(source, targetGameObject);
        }

        [ServerOrClient]
        private IInteractionSource GetActiveInteractionSource()
        {
            return InteractionDiscovery.GetActiveInteractionSource(this);
        }

        [AuthorityCheck(AuthorityKind.Revalidated)]
        [ServerRpc]
        private void CmdRunInventoryInteraction(GameObject target, GameObject sourceObject, string genericName, int targetComponentIndex)
        {
            if (!TryValidateInventorySource(sourceObject))
            {
                Log.Error(this, "Rejected inventory interaction from invalid source {source}", Logs.Generic, sourceObject);
                TargetRejectInteraction(Owner);
                return;
            }

            IInteractionSource source = sourceObject.GetComponent<IInteractionSource>();
            List<IInteractionTarget> targets = GetTargetsFromGameObject(source, target);
            InteractionEvent interactionEvent = new(source, null, source.GameObject.transform.position, Vector3.up);

            List<InteractionEntry> entries = InteractionPipeline.GetViableInteractions(source, targets, interactionEvent, CurrentIntent);

            InteractionIdentifier id = new(genericName, targetComponentIndex);

            if (!InteractionEntry.TryResolve(entries, id, out InteractionEntry chosenEntry))
            {
                Log.Error(target, "Failed to resolve inventory interaction {genericName} at target index {targetIndex}",
                    Logs.Generic, genericName, targetComponentIndex);

                TargetRejectInteraction(Owner);
                return;
            }

            if (!TryValidateGameplayGates(chosenEntry.Interaction, interactionEvent))
            {
                Log.Warning(this, "Rejected inventory interaction {genericName} due to gameplay gates", Logs.Generic, genericName);
                TargetRejectInteraction(Owner);
                return;
            }

            interactionEvent.Target = chosenEntry.Target;

            bool accepted = ServerRunWithAnimation(chosenEntry.Interaction, interactionEvent, () =>
            {
                InteractionReference reference = interactionEvent.Source.Interact(interactionEvent, chosenEntry.Interaction);
                TrackActiveInteraction(source, reference, chosenEntry.Interaction);
                if (chosenEntry.Interaction is IClientInteractionSource)
                {
                    if (Owner.IsValid)
                    {
                        TargetExecuteClientInventoryInteraction(Owner, target, sourceObject, genericName, targetComponentIndex, reference.Id);
                    }
                }
            });
            if (!accepted)
            {
                TargetRejectInteraction(Owner);
            }
        }

        /// <summary>
        /// Executes the interaction client-side
        /// </summary>
        /// <param name="target"></param>
        /// <param name="sourceObject"></param>
        /// <param name="interactionName"></param>
        /// <param name="referenceId"></param>
        [TargetRpc(RunLocally = true)]
        private void TargetExecuteClientInventoryInteraction(NetworkConnection conn, GameObject target, GameObject sourceObject, string genericName, int targetComponentIndex, int referenceId)
        {
            if (!IsOwner)
            {
                return;
            }

            try
            {
                IInteractionSource source = sourceObject.GetComponent<IInteractionSource>();
                List<IInteractionTarget> targets = GetTargetsFromGameObject(source, target);
                InteractionEvent interactionEvent = new(source, new InteractionTargetGameObject(target));
                List<InteractionEntry> entries = InteractionPipeline.GetViableInteractions(source, targets, interactionEvent, CurrentIntent);
                InteractionIdentifier id = new(genericName, targetComponentIndex);

                if (!InteractionEntry.TryResolve(entries, id, out InteractionEntry chosenInteraction))
                {
                    Log.Warning(this, "Observer failed to resolve inventory interaction {genericName} at target index {targetIndex}",
                        Logs.Generic, genericName, targetComponentIndex);

                    return;
                }

                interactionEvent.Target = chosenInteraction.Target;
                interactionEvent.Source.ClientInteract(interactionEvent, chosenInteraction.Interaction, new InteractionReference(referenceId));
                _delayedTracker.SetClientActive(source, referenceId);
            }
            finally
            {
                InteractionOutlineView.ClearPending();
            }
        }

        [ServerRpc]
        private void CmdCancelInteraction(int referenceId)
        {
            GetCombatNetwork()?.ClearPendingMeleeConnect();

            if (_delayedTracker.TryCancelServer(referenceId))
            {
                ClearActiveInteractionTracking();
            }
        }

        [Server]
        private void TrackActiveInteraction(IInteractionSource source, InteractionReference reference, IInteraction interaction)
        {
            _delayedTracker.TrackServer(source, reference, interaction);
            UpdateInteractionKneel(interaction);
        }

        [Server]
        private void ClearActiveInteractionTracking()
        {
            _delayedTracker.ClearServer();
            SetServerHold(InteractionAnimation.None);
            CombatInteractionNetwork combat = GetCombatNetwork();
            combat?.ClearPendingMeleeConnect();
            combat?.ClearMeleeAimPoint();
        }

        private void ClearClientActiveInteractionTracking()
        {
            _delayedTracker.ClearClient();
        }

        [Server]
        private void RefreshServerDelayedInteractionTracking()
        {
            if (!_delayedTracker.TryRefreshServerEnded())
            {
                return;
            }

            SetServerHold(InteractionAnimation.None);

            // Combat connect may still be pending when a DelayedInteraction ends.
            CombatInteractionNetwork combat = GetCombatNetwork();
            combat?.ClearPendingMeleeConnect();
            combat?.ClearMeleeAimPoint();

            if (Owner != null)
            {
                TargetNotifyDelayedInteractionEnded(Owner);
            }
        }

        [Client]
        private void RefreshClientDelayedInteractionTracking()
        {
            _delayedTracker.RefreshClient();
        }

        [TargetRpc]
        private void TargetNotifyDelayedInteractionEnded(NetworkConnection connection)
        {
            ClearClientActiveInteractionTracking();
            TakeFromCharacterEnded?.Invoke();
        }

        /// <summary>Clears optimistic UI when the server rejects an interaction for the owner.</summary>
        [Server]
        public void RejectInteractionForOwner()
        {
            if (Owner != null)
            {
                TargetRejectInteraction(Owner);
            }
        }

        /// <summary>Melee swing Rpc — no client DelayedInteraction; track id for cancel/aim paths.</summary>
        public void SetClientActiveDelayed(IInteractionSource source, int referenceId)
        {
            _delayedTracker.SetClientActive(source, referenceId);
        }

        private CombatInteractionNetwork GetCombatNetwork()
        {
            if (_combatNetwork == null)
            {
                _combatNetwork = GetComponent<CombatInteractionNetwork>();
            }

            return _combatNetwork;
        }

        [TargetRpc]
        private void TargetRejectInteraction(NetworkConnection connection)
        {
            ClearClientActiveInteractionTracking();
            InteractionOptimisticFeedback.ClearAll();
            InteractionOutlineView.ClearPending();
            TakeFromCharacterEnded?.Invoke();
        }

        private bool TryValidateGameplayGates(IInteraction interaction, InteractionEvent interactionEvent)
        {
            if (!InteractionPipeline.MatchesIntent(interaction, _currentIntent.Value))
            {
                return false;
            }

            return interactionEvent.Source.CanExecuteInteraction(interaction);
        }

        private bool TryValidateInventorySource(GameObject sourceObject)
        {
            if (sourceObject == null)
            {
                return false;
            }

            if (sourceObject == gameObject)
            {
                return true;
            }

            if (sourceObject.transform.IsChildOf(transform))
            {
                return true;
            }

            Hands hands = GetComponent<Hands>();
            Item item = sourceObject.GetComponent<Item>();

            if (hands != null && item != null && hands.SelectedHand?.ItemInHand == item)
            {
                return true;
            }

            return false;
        }
    }
}