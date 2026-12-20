#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Core;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Roles;
using UnityEngine;
using System.Collections;
using FishNet.Object.Synchronizing;
using SS3D.Interactions;
using System.ComponentModel;
using static UnityEngine.GraphicsBuffer;
using SS3D.Systems.Combat;
using SS3D.Systems.Interactions;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Utils;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Inventory stores all containers that are visible in slots on the player. That includes clothing, hands, id, backpack and others.
    /// It also handles doing a bunch of moving item around containers on the player and out of it.
    /// </summary>
    public sealed partial class HumanInventory : NetworkActor
    {
        /// <summary>
        /// List of containers present on the player, meaning, in the player HUD, shown as slots.
        /// </summary>
        private readonly SyncList<AttachedContainer> _containersOnPlayer = new();


        public delegate void InventoryContainerModifiedEventHandler(AttachedContainer container);
        public delegate void ContainerContentsEventHandler(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type);
        public delegate void Notify();

        // When a container is added to this inventory
        public event InventoryContainerModifiedEventHandler OnInventoryContainerAdded;

        // When a container is removed from this inventory
        public event InventoryContainerModifiedEventHandler OnInventoryContainerRemoved;

        // When the content of a container in this inventory changes
        public event ContainerContentsEventHandler OnContainerContentChanged;

        // When the inventory is done doing its setup
        public event Notify OnInventorySetUp;

        /// <summary>
        /// Fired when <see cref="CarriedWeight"/> may have changed (container add/remove or contents).
        /// </summary>
        public event Notify OnCarriedWeightChanged;

        // reference to the component allowing to display out of inventory containers.
        public ContainerViewer containerViewer;

        public List<AttachedContainer> Containers => _containersOnPlayer.Collection.ToList();

        /// <summary>The body's own slots (hands, worn gear and the slots worn gear adds, as pockets), without a copy. Not what bags hold.</summary>
        public IReadOnlyList<AttachedContainer> ContainersOnPlayer => _containersOnPlayer.Collection;

        /// <summary>Whether <paramref name="container"/> is one of the body's own slots (<see cref="ContainersOnPlayer"/>).</summary>
        public bool HasContainer(AttachedContainer container) => container != null && _containersOnPlayer.Contains(container);

        /// <summary>
        /// Total carried weight for encumbrance: every inventory container's recursive
        /// <see cref="AttachedContainer.Weight"/> (includes hands, worn gear, and nested contents).
        /// Always computed, never cached (Documents/design/inventory-storage.md §2, §7, §10).
        /// </summary>
        public float CarriedWeight
        {
            get
            {
                float total = 0f;
                foreach (AttachedContainer container in _containersOnPlayer)
                {
                    if (container == null)
                    {
                        continue;
                    }

                    total += container.Weight;
                }

                return total;
            }
        }

        /// <summary>
        /// The controllable body of the owning player
        /// </summary>
        public Entity Body;

        /// <summary>
        /// The hands used by this inventory
        /// </summary>
        public Hands Hands;

        /// <summary>
        /// Number of hands container on this inventory.
        /// </summary>
        public int CountHands => _containersOnPlayer.Where(x => x.Type == ContainerType.Hand).Count();

        /// <summary>
        /// Try to get a particular type of container in the inventory, and if there's multiple, try to get the one at the given position.
        /// </summary>
        /// <param name="position">The position of the container for a given type, if there's two pocket containers, it'd be 0 and 1</param>
        /// <param name="type"> The container we want back.</param>
        /// <returns></returns>
        public bool TryGetTypeContainer(ContainerType type, int position, out AttachedContainer typeContainer) 
        {
            int typeIndex = 0;
            foreach (var container in _containersOnPlayer) 
            {
                if(container.Type == type && position == typeIndex)
                {
                    typeContainer = container;
                    return true;
                }
                else if(container.Type == type)
                {
                    typeIndex++;
                }
            }
            typeContainer = null;
            return false;
        }

        protected override void OnAwake()
        {
            _containersOnPlayer.OnChange += SyncInventoryContainerChange;
        }

        /// <summary>
        /// Called on server and client whenever there's an operation on the attached Container synclist.
        /// The main role of this callback is to invoke events regarding the change of containers in the inventory for
        /// other scripts to update.
        /// </summary>
        private void SyncInventoryContainerChange(SyncListOperation op, int index, AttachedContainer oldContainer, AttachedContainer newContainer, bool asServer)
        {
            if (asServer)
            {
                return;
            }

            switch (op)
            {
                case SyncListOperation.Add:
                    // Server AddContainer already wires contents; clients only get this SyncList path.
                    SubscribeContainerContents(newContainer);
                    OnInventoryContainerAdded?.Invoke(newContainer);
                    OnCarriedWeightChanged?.Invoke();
                    break;
                case SyncListOperation.RemoveAt:
                    UnsubscribeContainerContents(oldContainer);
                    OnInventoryContainerRemoved?.Invoke(oldContainer);
                    OnCarriedWeightChanged?.Invoke();
                    break;
                case SyncListOperation.Complete:
                    foreach (AttachedContainer container in _containersOnPlayer)
                    {
                        SubscribeContainerContents(container);
                    }

                    OnCarriedWeightChanged?.Invoke();
                    break;
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!IsOwner)
            {
                return;
            }

            Hands.SetInventory(this);

            // Catch containers already present before OnChange (or if Complete already fired).
            foreach (AttachedContainer container in _containersOnPlayer)
            {
                SubscribeContainerContents(container);
            }
        }

        public void TriggerInventorySetup()
        {
            OnInventorySetUp?.Invoke();

            RpcInventorySetup();
        }

        [ObserversRpc]
        private void RpcInventorySetup()
        {
            OnInventorySetUp?.Invoke();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SetUpContainers();
            // Owning clients set this in OnStartClient; server/dedicated need it for Hands consumers.
            if (Hands != null)
            {
                Hands.SetInventory(this);
            }
        }

        /// <summary>
        /// Get the attached container on the Human prefab and put them in this inventory.
        /// Add only containers that display as slots in inventory.
        /// </summary>
        [Server]
        private void SetUpContainers()
        {
            var attachedContainers = GetComponentsInChildren<AttachedContainer>().Where(x => x.DisplayAsSlotInUI);
            foreach (var container in attachedContainers)
            {
                AddContainer(container);
                Log.Verbose(this, "Adding {container} container to inventory", Logs.Generic, container);
            }
        }

		protected override void OnDisabled()
		{
			base.OnDisabled();
		}

		/// <summary>
		/// Add a given container to this inventory, and register to a few events related to the container.
		/// Only use this method to remove a container to ContainersOnPlayer.
		/// </summary>
		[Server]
        private void AddContainer(AttachedContainer container)
        {
            _containersOnPlayer.Add(container);
            SubscribeContainerContents(container);
            container.OnItemAttached += HandleTryAddContainerOnItemAttached;
            container.OnItemDetached += HandleTryRemoveContainerOnItemDetached;

            // Be careful, destroying an inventory container will cause issue as when syncing with client, the attachedContainer will be null. 
            // Before destroying a container, consider disabling the behaviour or the game object it's on first to avoid this issue.
            container.OnAttachedContainerDisabled += RemoveContainer;

        }

        /// <summary>
        /// Remove a given container to this inventory, and unregister to a few events related to the container.
        /// Only use this method to remove a container to ContainersOnPlayer.
        /// </summary>
        [Server]
        private void RemoveContainer(AttachedContainer container)
        {
            _containersOnPlayer.Remove(container);
            UnsubscribeContainerContents(container);
            container.OnItemAttached -= HandleTryAddContainerOnItemAttached;
            container.OnItemDetached -= HandleTryRemoveContainerOnItemDetached;
            container.OnAttachedContainerDisabled -= RemoveContainer;
        }

        /// <summary>
        /// Wire content changes into <see cref="OnContainerContentChanged"/> (Main HUD icons, weight).
        /// Idempotent: safe on host where server <see cref="AddContainer"/> already subscribed.
        /// </summary>
        private void SubscribeContainerContents(AttachedContainer container)
        {
            if (container == null)
            {
                return;
            }

            container.OnContentsChanged -= HandleContainerContentChanged;
            container.OnContentsChanged += HandleContainerContentChanged;
        }

        private void UnsubscribeContainerContents(AttachedContainer container)
        {
            if (container == null)
            {
                return;
            }

            container.OnContentsChanged -= HandleContainerContentChanged;
        }

        /// <summary>
        /// Try to add a container to this inventory, check first if not already added.
        /// TODO: Should also check if it's the kind of container that can go in inventory.
        /// </summary>
        [Server]
        public bool TryAddContainer(AttachedContainer container)
        {
            if (!Containers.Contains(container))
            {
                AddContainer(container);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Try to remove a container already present in this inventory.
        /// </summary>
        [Server]
        public bool TryRemoveContainer(AttachedContainer container)
        {
            if (Containers.Contains(container))
            {
                RemoveContainer(container);
                return true;
            }
            return false;
        }

		/// <summary>
		/// Invoke OnContainerContentChanged; on the server a removal also drops what hung on the removed item.
		/// </summary>
		private void HandleContainerContentChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            OnContainerContentChanged?.Invoke(container,oldItem,newItem,type);
            OnCarriedWeightChanged?.Invoke();
            if (type == ContainerChangeType.Remove && IsServerInitialized)
            {
                DependentSlots.ServerDropUnsupported(this);
            }
        }

        /// <summary>
        /// Requests the server to drop an item out of a container
        /// </summary>
        /// <param name="item">The item to drop</param>
        public void ClientDropItem(Item item)
        {
            CmdDropItem(item.gameObject);
        }

        /// <summary>
        /// Requests the server to place an inventory item into the world at a point (UI drag-to-world,
        /// same placement rules as <see cref="SS3D.Systems.Inventory.Interactions.DropInteraction"/>).
        /// </summary>
        public void ClientPlaceItemInWorld(Item item, Vector3 point, Vector3 surfaceNormal)
        {
            if (item == null)
            {
                return;
            }

            if (TryGetComponent(out InteractionController interactions) && !interactions.BeginOwnerHandAction(
                    Entities.Humanoid.Body.InteractionAnimation.ChooseClip(InteractionClip.PutDown, point.y - transform.position.y), point))
            {
                return;
            }

            CmdPlaceItemInWorld(item.gameObject, point, surfaceNormal);
        }

        /// <summary>
        /// Use it to switch between active hands.
        /// </summary>
        /// <param name="container">This AttachedContainer should be the hand to activate.</param>
        public void ActivateHand(AttachedContainer container)
        {
            Hands.CmdSetActiveHand(container);
        }

        [AuthorityCheck(AuthorityKind.Revalidated)]
        [ServerRpc]
        private void CmdDropItem(GameObject gameObject)
        {
            if (Hands == null || Hands.SelectedHand == null || !Hands.SelectedHand.CanUseHand)
                return;

            Item item = gameObject.GetComponent<Item>();
            if (item == null)
            {
                return;
            }

            AttachedContainer attachedTo = item.Container;
            if (attachedTo == null)
            {
                return;
            }

            if (!containerViewer.CanModifyContainer(attachedTo))
            {
                return;
            }

            // Taking an item out of a placed locker or crate changes its saved contents (object-setup-persistence Q14).
            MapEditorSetupTracker.Track(Owner, () => ItemLifecycle.ServerReleaseInPlace(item), attachedTo.gameObject);
        }

        [AuthorityCheck(AuthorityKind.Revalidated)]
        [ServerRpc]
        private void CmdPlaceItemInWorld(GameObject itemObject, Vector3 point, Vector3 surfaceNormal)
        {
            if (!RpcInput.IsInStation(point) || !RpcInput.IsDirection(surfaceNormal))
                return;

            if (Hands == null || Hands.SelectedHand == null || !Hands.SelectedHand.CanUseHand)
                return;

            Item item = itemObject != null ? itemObject.GetComponent<Item>() : null;
            IItemDropReceiver receiver = DropReceiverAt(point);
            if (item == null || !CanPlaceInventoryItemInWorld(item, point, surfaceNormal, receiver != null))
            {
                return;
            }

            System.Action place = receiver != null
                ? () => receiver.ServerReceiveDrop(item, NetworkObject)
                : () => ServerPlaceItemInWorld(item, point);

            // The item leaves the hand when the hand reaches the surface (animation pass Phase 4).
            if (!TryGetComponent(out InteractionController interactions))
            {
                place();
                return;
            }

            int clip = Entities.Humanoid.Body.InteractionAnimation.ChooseClip(InteractionClip.PutDown, point.y - transform.position.y);
            interactions.ServerRunHandAction(clip, point,
                () => item != null && Hands != null && Hands.SelectedHand != null && Hands.SelectedHand.CanUseHand
                    && CanPlaceInventoryItemInWorld(item, point, surfaceNormal, receiver != null),
                place);
        }

        private static IItemDropReceiver DropReceiverAt(Vector3 point)
        {
            foreach (Collider collider in Physics.OverlapSphere(point, 0.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (collider.GetComponentInParent<IItemDropReceiver>() is { } receiver)
                {
                    return receiver;
                }
            }

            return null;
        }

        [Server]
        private void ServerPlaceItemInWorld(Item item, Vector3 point)
        {
            Hands hands = GetComponent<Hands>();
            Hand hand = hands != null ? hands.SelectedHand : null;
            Quaternion rotation = ItemPlacement.WorldRotation(item, transform.eulerAngles.y);
            if (hand != null && hand.ItemInHand == item)
            {
                hand.PlaceHeldItemOutOfHand(point, rotation);
                return;
            }

            item.GiveOwnership(null);
            ItemLifecycle.ServerReleaseToWorld(item, point, rotation, onSurface: true);
        }

        /// <summary>
        /// Placement checks for UI drag-to-world: container permission, hand range, and a mostly-upward
        /// surface (any surface with <paramref name="anySurface"/>, for an <see cref="IItemDropReceiver"/>). Line-of-sight uses an unmasked ray from the entity ViewPoint (tile floors are often
        /// not on the Default layer, so DropInteraction's Default-only mask is too strict here).
        /// </summary>
        [Server]
        private bool CanPlaceInventoryItemInWorld(Item item, Vector3 point, Vector3 surfaceNormal, bool anySurface)
        {
            AttachedContainer attachedTo = item.Container;
            if (attachedTo == null || !attachedTo.CanRemoveItem(item) || containerViewer == null || !containerViewer.CanModifyContainer(attachedTo))
            {
                return false;
            }

            Hands hands = GetComponent<Hands>();
            Hand hand = hands != null ? hands.SelectedHand : null;
            if (hand == null || !ReachLead.InReach(hand, hand.ReachOrigin, from => hand.GetInteractionRange().IsInRange(from, point)))
            {
                return false;
            }

            // Allow slightly steeper floors than DropInteraction's 10° — tile meshes are rarely flat.
            const float maxSurfaceAngle = 35f;
            if (!anySurface && Vector3.Angle(surfaceNormal, Vector3.up) > maxSurfaceAngle)
            {
                return false;
            }

            Entity entity = GetComponent<Entity>();
            if (entity == null)
            {
                entity = GetComponentInParent<Entity>();
            }

            if (entity == null || entity.ViewPoint == null)
            {
                return false;
            }

            Vector3 viewPosition = entity.ViewPoint.transform.position;
            Vector3 toPoint = point - viewPosition;
            float distance = toPoint.magnitude;
            if (distance < 0.01f)
            {
                return false;
            }

            // Skip this body's own colliders: from the eyes, a drop near the feet passes the head and chest, and how
            // much of them the ray grazes depends on the pose, so short drops were refused at random.
            Vector3 direction = toPoint / distance;
            if (!LineOfSight.TryGetFirstHitIgnoring(
                    viewPosition,
                    direction,
                    distance + 0.25f,
                    StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers),
                    entity.transform,
                    out RaycastHit hit,
                    QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            return Vector3.Distance(point, hit.point) <= 0.35f;
        }


        /// <summary>
        /// Requests the server to transfer an item from one container to another, at the given slot position.
        /// </summary>
        /// <param name="item">The item to transfer</param>
        /// <param name="targetContainer">Into which container to move the item</param>
        public void ClientTransferItem(Item item, Vector2Int position, AttachedContainer targetContainer)
        {
            if (item == null || targetContainer == null)
            {
                return;
            }

            // A second click for a move already on its way changes nothing, and a hand about to be filled takes
            // nothing more.
            AttachedContainer headed = Pending.Destination(item);
            Hand targetHand = StorageMovePlanner.HandOf(Hands, targetContainer);
            Item arriving = targetHand != null ? HeldAfterPending(targetHand) : null;
            if (headed == targetContainer || (arriving != null && arriving != targetHand.ItemInHand))
            {
                return;
            }

            // Where the item will be once waiting moves land.
            AttachedContainer from = headed != null ? headed : item.AppliedHolder;
            if (headed != null && !TryPlanStorageMove(from, targetContainer, out _))
            {
                // A move with no reach would land in the same frame as the waiting one: click again once it has arrived.
                return;
            }
            // With nothing on its way what this peer sees is current: no reach for a move the server would refuse.
            if (!Pending.Any && from != targetContainer
                && ((from != null && !from.CanRemoveItem(item)) || !targetContainer.CanContainItemAtPosition(item, position)))
            {
                return;
            }

            if (TryPlanStorageMove(from, targetContainer, out StorageMove move)
                && (!Hands.SelectedHand.CanActNow() || !BeginOwnerStorageMove(item, from, targetContainer, move)))
            {
                return;
            }

            CmdTransferItem(item.gameObject, position, targetContainer);
        }

        [AuthorityCheck(AuthorityKind.Revalidated)]
        [ServerRpc]
        private void CmdTransferItem(GameObject itemObject, Vector2Int position, AttachedContainer container)
        {
            // A waiting storage move lands first: this one may build on it (storing what was just taken).
            if (TryGetComponent(out InteractionController interactions))
            {
                interactions.CompleteReplaceableAction();
            }

            Item item = itemObject != null ? itemObject.GetComponent<Item>() : null;
            if (item == null || item.Container == null || !CanTransfer(item, item.Container, position, container))
            {
                // The owner may be showing this move already: take it back.
                if (item != null)
                {
                    RpcCancelStorageMove(item);
                }

                return;
            }

            AttachedContainer itemContainer = item.Container;
            // Both ends may be placed containers whose saved contents change (object-setup-persistence Q14).
            System.Action transfer = () =>
            {
                bool moved = false;
                MapEditorSetupTracker.Track(Owner, () => moved = itemContainer.TransferItemToOther(item, position, container),
                    itemContainer.gameObject, container.gameObject);
                if (moved)
                {
                    StorageAudio.ServerPlayRustle(itemContainer, container);
                }
            };
            if (!TryPlanStorageMove(itemContainer, container, out StorageMove move))
            {
                transfer();
                return;
            }

            // At contact the same checks again: the item still where it was, still fitting, the hand still usable.
            ServerRunStorageMove(item, move, () => item != null && itemContainer != null && container != null && item.Container == itemContainer
                && move.Hand != null && move.Hand.CanUseHand && CanTransfer(item, itemContainer, position, container), transfer);
        }

        [Server]
        private bool CanTransfer(Item item, AttachedContainer from, Vector2Int position, AttachedContainer to)
        {
            if (Hands == null || Hands.SelectedHand == null || !Hands.SelectedHand.CanUseHand)
            {
                return false;
            }

            if (to == null)
            {
                Log.Error(this, "Client sent a null or despawned container to transfer into");
                return false;
            }

            // Can't put an item in its own container
            if (item.GetComponentsInChildren<AttachedContainer>().AsEnumerable().Contains(to))
            {
                Log.Warning(this, "can't put an item in its own container");
                return false;
            }

            return containerViewer.CanModifyContainer(from) && containerViewer.CanModifyContainer(to)
                && from.CanRemoveItem(item)
                && Hands.SelectedHand.CanInteract(to.gameObject) && to.CanContainItemAtPosition(item, position);
        }



        /// <summary>
        /// Interact with a container at a certain position. Transfer items from selected hand to container, or from container to selected hand.
        /// </summary>
        /// <param name="container">The container being interacted with.</param>
        /// <param name="position">Position of the slot where the interaction happened.</param>
        public void ClientInteractWithContainerSlot(AttachedContainer container, Vector2Int position)
        {
            if (Hands == null)
            {
                return;
            }
            Item item = container.ItemAt(position);
            // An item on its way elsewhere has left this slot as far as the next click goes.
            if (item != null && Pending.Destination(item) is { } destination && destination != container)
            {
                item = null;
            }

            if(container == Hands.SelectedHand.Container && item != null)
            {
                GetComponent<InteractionController>().InteractInHand(item.gameObject, Hands.SelectedHand.gameObject);
                return;
            }

            // If selected hand is empty and an item is present on the slot position in the container, transfer it to hand.
            // A gun that takes both hands goes in the selected hand like anything else.
            Item held = HeldAfterPending(Hands.SelectedHand);
            if (held == null)
            {
                // The selected hand may still show an item on its way out: it counts as free.
                if (item != null
                    && TwoHandedWeaponRules.TryResolveHandForItem(Hands, item, Hands.SelectedHand, out Hand targetHand, Hands.SelectedHand)
                    && targetHand?.Container != null)
                {
                    // A stack joins the one another hand already carries rather than fill this one too.
                    Hand gathering = Hands.GatheringHand(item);
                    ClientTransferItem(item, Vector2Int.zero, gathering != null ? gathering.Container : targetHand.Container);
                }
            }
            // If selected hand has an item and there's no item on the slot in the container, transfer it to container slot.
            else
            {
                if (item == null)
                {
                    // A slot whose item is still on its way out takes it: the server lands that move first.
                    if (container.ItemAt(position) != null || container.CanContainItemAtPosition(held, position))
                    {
                        ClientTransferItem(held, position, container);
                    }
                }
            }
        }


        public bool HasPermission(IDPermission permission)
        {
            if (permission == null)
            {
                return true;
            }

            if (!SubSystems.TryGet(out IdAccessSubSystem idAccess))
            {
                return false;
            }

            AccessMask required = IdAccessPermissionMapper.FromLegacyPermission(permission);
            return idAccess.CheckAccess(this, required, device: null).Passed;
        }

        public bool HasAccess(AccessMask requiredAccess)
        {
            if (requiredAccess.IsNone)
            {
                return true;
            }

            if (!SubSystems.TryGet(out IdAccessSubSystem idAccess))
            {
                return false;
            }

            return idAccess.CheckAccess(this, requiredAccess, device: null).Passed;
        }

        /// <summary>
        /// When an item is added to one of the inventory containers, check if this item has some containers that should be displayed by the inventory too.
        /// Add them to it if that's the case. E.g. a jumpsuit with pockets.
        /// </summary>
        private void HandleTryAddContainerOnItemAttached(object sender, Item item)
        {
            var parentContainer = (AttachedContainer)sender;
            var itemContainers = item.GetComponentsInChildren<AttachedContainer>().Where(x=> x.DisplayAsSlotInUI);
            
            foreach (var container in itemContainers)
            {
                if( container.GetComponentInParent<Item>() != item)
                {
                    continue;
                }
                // If the item is held in hand, ignore it, it's not worn by the player so it shouldn't add yet any containers.
                if (parentContainer == null || parentContainer.Type == ContainerType.Hand)
                {
                    continue;
                }

                if (!_containersOnPlayer.Contains(container))
                {
                    AddContainer(container);
                }
            }    
        }

        /// <summary>
        /// When removing an item from one the inventory containers, check if that item had some containers like pockets part of the inventory,
        /// and remove them too if that's the case.
        /// </summary>
        private void HandleTryRemoveContainerOnItemDetached(object sender, Item item)
        {
            var parentContainer = (AttachedContainer)sender;
            var itemContainers = item.GetComponentsInChildren<AttachedContainer>();
            foreach (var container in itemContainers)
            {
                // If the item is held in hand, ignore it, it's not worn by the player so it shouldn't remove any containers.
                if (parentContainer == null || parentContainer.Type == ContainerType.Hand)
                {
                    continue;
                }

                if (_containersOnPlayer.Contains(container))
                {
                    RemoveContainer(container);
                    Log.Warning(this, $"invoke {container} removed");
                }
            }
        }
    }
}
