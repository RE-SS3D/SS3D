using System;
using System.Collections.Generic;
using System.Linq;
using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.Combat;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Systems.Inventory.Containers
{

    /// <summary>
    /// Handle selections of the active hands, changing colors of active hand slot, and using controls such as dropping or swapping hands.
    /// Also acts as a controller for all hands present on the player.
    /// </summary>
    [RequireComponent(typeof(HumanInventory))]
    public partial class Hands : NetworkActor, IHandsController
    {
        /// <summary>
        /// List of hands currently on the player, should be modified on server only.
        /// </summary>
        [SerializeField] public List<Hand> PlayerHands;


        private Controls.HotkeysActions _controls;
        private bool _controlsInitialized;

        /// <summary>Whether this client has the hand keys bound to this body.</summary>
        public bool HasControls => _controlsInitialized;

        /// <summary>The owner's drop key (a tap or a hold).</summary>
        private DropAim _drop;

        /// <summary>
        /// Reference to the inventory linked to Hands.
        /// </summary>
        [NonSerialized]
        public HumanInventory Inventory;

        /// <summary>
        /// The selected hand, should be part of PlayerHands list.
        /// </summary>
        private readonly SyncVar<Hand> _selectedHand = new();

        /// <summary>
        /// The currently active hand
        /// </summary>
        public Hand SelectedHand => _selectedHand.Value;

        /// <summary>Owner: the drop key is held long enough that the arm aims the drop at the cursor.</summary>
        public bool IsAimingDrop => _drop != null && _drop.IsAiming;

        /// <summary>Where this body is aiming a drop (the drop key held), for the other clients.</summary>
        private readonly SyncVar<DropAimState> _dropAimState = new();

        protected override void OnAwake()
        {
            base.OnAwake();
            _selectedHand.OnChange += SyncSelectedHand;
            _dropAimState.OnChange += SyncDropAim;
        }

        /// <summary>
        /// A list of all containers linked to all hands on player.
        /// </summary>
        public List<AttachedContainer> HandContainers => PlayerHands.Select(x => x.Container).ToList();

        public override void OnStartServer()
        {
            base.OnStartServer();
            foreach(Hand hand in PlayerHands)
            {
                hand.HandsController = this;
                hand.OnHandDisabled += HandleHandRemoved;
                if (hand.Container != null)
                {
                    hand.Container.OnItemAttached += HandleHandItemAttached;
                }
            }
            // Set the selected hand to be the first available one.
            _selectedHand.Value = PlayerHands.FirstOrDefault();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            // Every client shows a hand opening as it lets go (a drop, a throw, a put-down).
            if (!TryGetComponent(out HumanoidHandRelease _))
            {
                gameObject.AddComponent<HumanoidHandRelease>();
            }

            // And a dragging hand holding on to the body it drags.
            if (!TryGetComponent(out HumanoidDragHold _))
            {
                gameObject.AddComponent<HumanoidDragHold>();
            }

            if (!TryGetComponent(out HumanoidDropPoint pose))
            {
                pose = gameObject.AddComponent<HumanoidDropPoint>();
            }

            // A body already aiming a drop when this client first sees it.
            if (_dropAimState.Value.Active && !IsOwner)
            {
                pose.Aim(_dropAimState.Value.Side, _dropAimState.Value.Point);
            }

            // And a hand pointing where the owner middle-clicked (told through CmdPoint; a point is too short to store for late joiners).
            if (!TryGetComponent(out HumanoidPointGesture _))
            {
                gameObject.AddComponent<HumanoidPointGesture>();
            }

            // And a lit flashlight aimed with the arm where the owner looks (the right button held; told through CmdLook).
            if (!TryGetComponent(out HumanoidLightAim _))
            {
                gameObject.AddComponent<HumanoidLightAim>();
            }
        }

        public override void OnOwnershipServer(NetworkConnection prevOwner)
        {
            base.OnOwnershipServer(prevOwner);
            // Whoever had the body is not aiming or looking with it any more.
            _dropAimState.Value = default;
            _headLookState.Value = default;
        }

        /// <summary>
        /// After a two-hand rifle lands in its required hand (pickup/transfer auto-route), make that
        /// hand active so the HUD and verbs match the grip.
        /// </summary>
        [Server]
        private void HandleHandItemAttached(object sender, Item item)
        {
            if (!TwoHandedWeaponRules.RequiresBothHands(item, out HandSide requiredSide))
            {
                return;
            }

            Hand grip = TwoHandedWeaponRules.FindHand(this, requiredSide);
            if (grip == null || sender as AttachedContainer != grip.Container)
            {
                return;
            }

            _selectedHand.Value = grip;
        }

        [Server]
        public void ServerSelectHand(Hand hand)
        {
            if (hand == null || !PlayerHands.Contains(hand))
            {
                return;
            }

            _selectedHand.Value = hand;
        }

        /// <summary>
        /// Sync for clients. Active-hand highlighting now lives on the Main HUD gear strip
        /// (HandsGearStrip.SetActiveHand), driven by MainHudSubSystem watching SelectedHand — nothing
        /// left to do here beyond the SyncVar itself.
        /// </summary>
        public void SyncSelectedHand(Hand oldHand, Hand newHand, bool asServer)
        {
        }

        /// <summary>
        /// Link this hands controller to an inventory. Safe on server and client.
        /// </summary>
        public void SetInventory(HumanInventory inventory) => Inventory = inventory;

        /// <summary>
        /// Owner: binds the hand keys whenever this client gets the body. Not on the loadout's one-shot
        /// <see cref="HumanInventory.OnInventorySetUp"/>: a player who reconnects to their body gets no loadout, and swap
        /// hands, drop, pockets and pointing stayed dead (v0.24 playtest).
        /// </summary>
        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            if (!IsOwner)
            {
                return;
            }

            // HumanInventory links only a body owned from its spawn.
            if (Inventory == null)
            {
                Inventory = GetComponent<HumanInventory>();
            }

            SetUpControls();
        }

        private void SetUpControls()
        {
            if (_controlsInitialized)
                return;

            InputSubSystem input = SubSystems.Get<InputSubSystem>();
            _controls = input.Inputs.Hotkeys;
            _controls.SwapHands.performed += HandleSwapHands;
            _pointAim = new PointAim(this, input.Point);
            _headLook = new HeadLookAim(this, input.Inputs.Interactions.ViewInteractions);
            _drop = new DropAim(this, _controls.Drop);
            _controls.Drop.performed += HandleDropPressed;
            _controls.ToggleInternalClothing.performed += HandleTogglePockets;
            AddHandle(UpdateEvent.AddListener(HandleDropAimUpdate));
            _controlsInitialized = true;
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();

            // Death removes ownership before destroying Hands. Subscription lifetime must not
            // depend on current ownership or callbacks keep a destroyed component alive.
            if (_controlsInitialized)
            {
                _controls.SwapHands.performed -= HandleSwapHands;
                _controls.Drop.performed -= HandleDropPressed;
                _controls.ToggleInternalClothing.performed -= HandleTogglePockets;
                _controlsInitialized = false;
            }
        }

        [Client]
        private void HandleSwapHands(InputAction.CallbackContext context)
        {
            // Swapping calls off a drop (and a point) at once, before the server has swapped.
            _drop?.Cancel();
            _pointAim?.Cancel();

            // We don't swap hand if there's a single one.
            if (!IsOwner || !enabled || PlayerHands.Count <= 1)
            {
                return;
            }

            int index = PlayerHands.FindIndex(0, x => x == SelectedHand);
            if (index < 0)
            {
                return;
            }

            Hand next = PlayerHands[(index + 1) % PlayerHands.Count];
            if (!CanSelectHand(next))
            {
                return;
            }

            CmdNextHand();
        }

        /// <summary>
        /// Set the Active hand of the Player to be the AttachedContainer passed in parameter.
        /// Do nothing if the parameter is the already active parameter.
        /// </summary>
        /// <param name="selectedContainer">This AttachedContainer should only be a hand.</param>
        [AuthorityCheck(AuthorityKind.OwnerOfArgument)]
        [ServerRpc]
        public void CmdSetActiveHand(AttachedContainer selectedContainer)
        {

            Hand hand = PlayerHands.FirstOrDefault(x => x.Container == selectedContainer);

            if (hand == selectedContainer)
            {
                Log.Warning(this, "Hand already selected");
                return;
            }

            if (!HandContainers.Contains(selectedContainer))
            {
                Log.Warning(this, "no hand with the passed container in parameter");
                return;
            }

            if (hand != null)
            {
                if (!CanSelectHand(hand))
                {
                    return;
                }

                _selectedHand.Value = hand;
            }
            else
            {
                Log.Error(this, "selectedContainer is not in HandContainers.");
            }
        }

        [Client]
        private void HandleDropPressed(InputAction.CallbackContext context)
        {
            // Drop on the hand holding a drag lets go of the drag instead of dropping an item (M15).
            if (IsOwner && enabled && DragHands.IsDraggingHand(SelectedHand))
            {
                GetComponentInParent<HumanoidLivingController>()?.CmdReleaseDrag();
                return;
            }

            // A drop takes the arm: a point comes down first.
            _pointAim?.Cancel();
            _drop.Press();
        }

        private void HandleDropAimUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            _drop?.Tick();
            _pointAim?.Tick();
            _headLook?.Tick();
        }

        /// <summary>The owner is aiming a drop with that side's hand: the others are shown it pointing.</summary>
        [AuthorityCheck(AuthorityKind.ServerDerived, "the caller's own selected hand; the point only poses its aim for others")]
        [ServerRpc]
        public void CmdAimDrop(HandSide side, Vector3 point)
        {
            if (!RpcInput.IsFinite(point) || SelectedHand == null || SelectedHand.Side != side || !SelectedHand.CanDropHeldItem())
            {
                return;
            }

            _dropAimState.Value = new DropAimState { Active = true, Side = side, Point = point };
        }

        /// <summary>The owner called the drop off.</summary>
        [ServerRpc]
        public void CmdStopDropAim() => _dropAimState.Value = default;

        /// <summary>
        /// The drop key let go while aiming: the selected hand's item is tossed toward <paramref name="point"/> from
        /// <paramref name="from"/>, where the owner sees it held.
        /// </summary>
        [AuthorityCheck(AuthorityKind.Revalidated, "CanDropHeldItem; DropRules clamps the target and the release point")]
        [ServerRpc]
        public void CmdDropToward(HandSide side, Vector3 point, Vector3 from)
        {
            _dropAimState.Value = default;
            Hand hand = SelectedHand;
            if (hand == null || hand.Side != side || !RpcInput.IsFinite(point) || !hand.CanDropHeldItem())
            {
                return;
            }

            // Before the item leaves, so the others know how it goes by the time they see it go.
            RpcDropReleased(side, point);
            hand.DropToward(point, from);
        }

        [ObserversRpc(ExcludeOwner = true)]
        private void RpcDropReleased(HandSide side, Vector3 point)
        {
            if (TryGetComponent(out HumanoidHandRelease release))
            {
                release.PlayPredicted(side, point - transform.position);
            }

            if (TryGetComponent(out HumanoidDropPoint pose))
            {
                pose.LetGo(side, point);
            }
        }

        private void SyncDropAim(DropAimState oldState, DropAimState newState, bool asServer)
        {
            // The owner points from its own mouse.
            if (asServer || IsOwner || !TryGetComponent(out HumanoidDropPoint pose))
            {
                return;
            }

            if (newState.Active)
            {
                pose.Aim(newState.Side, newState.Point);
            }
            else
            {
                pose.StopAiming();
            }
        }

        /// <summary>
        /// Opens pocket containers via ContainerViewer (StoragePanelHost listens) —
        /// replaces the old internal-clothing UI toggle.
        /// </summary>
        [Client]
        private void HandleTogglePockets(InputAction.CallbackContext context)
        {
            if (!IsOwner || !enabled || Inventory?.containerViewer == null)
            {
                return;
            }

            for (int i = 0; Inventory.TryGetTypeContainer(ContainerType.Pocket, i, out AttachedContainer pocket); i++)
            {
                Inventory.containerViewer.CmdShowContainerUI(pocket);
            }
        }

        [ServerRpc]
        private void CmdNextHand()
        {
            NextHand();
        }

        [Server]
        private void NextHand()
        {
            if (PlayerHands.Count == 0)
            {
                return;
            }

            int index = PlayerHands.FindIndex(0, x => x == SelectedHand);
            if (index < 0)
            {
                index = 0;
            }

            for (int step = 1; step <= PlayerHands.Count; step++)
            {
                Hand candidate = PlayerHands[(index + step) % PlayerHands.Count];
                if (CanSelectHand(candidate))
                {
                    _selectedHand.Value = candidate;
                    return;
                }
            }
        }

        /// <summary>False while the hand is reserved by a two-hand firearm in the other grip.</summary>
        public bool CanSelectHand(Hand hand)
        {
            return hand != null && !TwoHandedWeaponRules.IsHandReserved(hand, this);
        }

        /// <summary>
        /// The source of interaction is either the active hand or the tool held in active hand.
        /// </summary>
        [ServerOrClient]
        public IInteractionSource GetActiveInteractionSource()
        {
            // If no hand is selected, there's no interaction source.
            if (SelectedHand == null) return null;

            IInteractionSource tool = SelectedHand.GetActiveTool();
            if(tool != null)
            {
                return tool;
            }
            else
            {
                return SelectedHand;
            }
        }

        /// <summary>
        /// Change selected hand if the selected hand is removed.
        /// </summary>
        /// <param name="hand"></param>
        [Server]
        public void HandleHandRemoved(Hand hand)
        {
            if (hand?.Container != null)
            {
                hand.Container.OnItemAttached -= HandleHandItemAttached;
            }

            if (!PlayerHands.Remove(hand))
            {
                return;
            }

            if(PlayerHands.Count == 0)
            {
                _selectedHand.Value = null;
                return;
            }

            if (hand == SelectedHand)
            {
                NextHand();
            }
            
        }

        [Server]
        public void AddHand(Hand hand)
        {
            PlayerHands.Add(hand);
            hand.HandsController = this;
            hand.OnHandDisabled += HandleHandRemoved;
            if (hand.Container != null)
            {
                hand.Container.OnItemAttached += HandleHandItemAttached;
            }

            if(PlayerHands.Count == 1)
            {
                _selectedHand.Value = hand;
            }
        }


    }
}
