using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Coimbra;
using FishNet.Component.Transforming;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using SS3D.Utils;
using System.Linq;
using UnityEngine;
using UnityEngine.Serialization;
using SS3D.Core;
using SS3D.Core.Behaviours;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// An item describes what is held in a container.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(NetworkTransform))]
    [RequireComponent(typeof(Selectable))]
    [RequiredLayer("Items")]
    public class Item : InteractionSource, IInteractionTarget, IWorldObjectAsset, ISetupRecordRoot, IDragTarget, IMatterStowable,
        IFreeObject
    {
        [SerializeField]
#if UNITY_EDITOR
        [ReadOnly]
        [Header("This field is filled automatically by the AssetData system.")]
#endif
        private ObjectAssetReference _asset;

        #region Item
        [Header("Item settings")]
        [FormerlySerializedAs("Name")]
        [SerializeField] private string _name;

        [FormerlySerializedAs("Weight")]
        [SerializeField] private float _weight;

        [Tooltip("Physical size tier, checked against a container's MaxSizeClass fit ceiling."), SerializeField]
        private SizeClass _sizeClass = SizeClass.Normal;

        [Tooltip("Too heavy to pick up or store anywhere: it stays in the world and can only be dragged (a Syndicate bomb)."), SerializeField]
        private bool _tooHeavyToLift;

        [Tooltip("If greater than 1, identical items (same source asset) collapse into one stack up to this count."), SerializeField]
        private int _maxStackSize = 1;

        [Tooltip("Stack count a freshly spawned instance starts with (loadouts, map-placed stock). Clamped to the stack size."), SerializeField]
        private int _initialStackCount = 1;

        /// <summary>
        /// How many units this item instance currently represents. Only meaningful when MaxStackSize > 1.
        /// </summary>
        private readonly SyncVar<int> _stackCount = new(1);

        [FormerlySerializedAs("Traits")]
        [SerializeField] private List<Trait> _startingTraits;

        [SerializeField] private Rigidbody _rigidbody;

        private Sprite _sprite;

        [Header("Attachment settings")]

        [Tooltip("a point we use to know how the item should be oriented when held in a hand")]
        public Transform AttachmentPoint;

        [Tooltip("same point but for the left hand, in cases where it's needed")]
        public Transform AttachmentPointAlt;

        [Tooltip("the left hand takes the grip mirrored across the item's Z instead of its X: for a handle out to one side of X")]
        public bool MirrorGripAcrossZ;

        [Header("Pose settings")]

        [Tooltip("Euler rotation the item lies at on the floor, at yaw 0 (e.g. -90 X so a long item lies on its side). "
            + "Spawns, drops and placements compose yaw with it. Keep the prefab root rotation equal to it.")]
        [SerializeField] private Vector3 _restRotation;

        [Tooltip("The item stands at rest on purpose (a can, a tank, a boot), so its rest pose need not lie flat. "
            + "Only the editor audit reads it.")]
        [SerializeField] private bool _restsUpright;

        [Tooltip("Off: the inventory icon renders the item at its rest rotation. On: it uses Icon Rotation.")]
        [SerializeField] private bool _overrideIconRotation;

        [Tooltip("Euler rotation the inventory icon renders the item at, when Override Icon Rotation is on.")]
        [SerializeField] private Vector3 _iconRotation;

        /// <summary>
        /// The list of characteristics this Item has
        /// </summary>
        private readonly SyncList<Trait> _traits = new();

        /// <summary>What holds the item: the one replicated source for where every peer presents it (<see cref="ItemPlacementApplier"/>).</summary>
        private readonly SyncVar<ItemHolder> _holder = new();

        /// <summary>Whether any hold keeps the item in place; <see cref="ServerSetHold"/> writes both.</summary>
        private readonly SyncVar<bool> _anchored = new();

        /// <summary>Server physics: holds, launches and floor support (<see cref="ItemPhysics"/>).</summary>
        private readonly ItemPhysics _physics = new();

        /// <summary>The body dragging this item on a rope, and the rope's hand: replicated so every peer's <see cref="DragRegistry"/> knows who drags what.</summary>
        private readonly SyncVar<NetworkObject> _draggerObject = new();
        private readonly SyncVar<HandSide> _draggerHand = new();
        /// <summary>Dragging this item on a rope, on physics: <see cref="ItemDrag"/>, which the <see cref="IDragTarget"/> members forward to.</summary>
        private readonly ItemDrag _drag = new();

        /// <summary>Its name with the label a hand labeler stuck on it (<see cref="NameLabelSubSystem"/>).</summary>
        public string Name => NameLabelSubSystem.Labelled(PlainName, NameLabelSubSystem.LabelOf(NetworkObject));

        public string PlainName
        {
            get
            {
                if (!string.IsNullOrEmpty(_name))
                {
                    return _name;
                }

                string objectName = gameObject.name;
                const string cloneSuffix = "(Clone)";
                if (objectName.EndsWith(cloneSuffix))
                {
                    objectName = objectName[..^cloneSuffix.Length].TrimEnd();
                }

                return objectName;
            }
        }

        /// <summary>
        /// This item's own weight. Does not include the recursive weight of anything stored inside it —
        /// see AttachedContainer.Weight for that (Documents/design/inventory-storage.md §2, §7).
        /// </summary>
        public float Weight => _weight;

        public SizeClass SizeClass { get => _sizeClass; internal set => _sizeClass = value; } // Set, on every peer, by an item that folds up.

        /// <summary>No hand, slot or container takes this item; it moves only by dragging or physics.</summary>
        public bool TooHeavyToLift => _tooHeavyToLift;

        /// <summary>
        /// False for a prefab asset. When the server despawns an item in the tick it changed a SyncList holding it,
        /// FishNet writes the item's PrefabId and the host's client reads back the prefab asset itself. Also false
        /// while Unity destroys the DontDestroyOnLoad scene's objects at quit or Play Mode exit.
        /// </summary>
        public bool IsSceneInstance => gameObject.scene.IsValid();

        public int MaxStackSize => _maxStackSize;

        public bool IsStackable => _maxStackSize > 1;

        public int StackCount => _stackCount.Value;

        public int InitialStackCount => _initialStackCount;

        public ReadOnlyCollection<Trait> Traits => ((List<Trait>) _traits.Collection).AsReadOnly();

        /// <summary>What holds the item, replicated on the item itself. Only the server sets it (<see cref="SetHolder"/>).</summary>
        public ItemHolder Holder => _holder.Value;

        /// <summary>
        /// The container that stores the item, from its own replicated <see cref="Holder"/>: every peer agrees once the
        /// holder arrives, whatever order the containers' own messages come in. Null while loose or in a pipe, and on a client
        /// that hasn't spawned the container (out of range), until it does.
        /// </summary>
        public AttachedContainer Container => ItemPlacementApplier.ContainerOf(_holder.Value, Placement);

        /// <summary>On this peer, the container the item is presented in now (parented, frozen, hidden as it keeps items).</summary>
        public AttachedContainer AppliedHolder => Placement.Applied;

        /// <summary>In storage, not in a hand: an open container it is doesn't boil off (matter model Decision 71).</summary>
        bool IMatterStowable.IsStowed => Container != null && Container.Type != ContainerType.Hand;

        /// <summary>On this peer, whether the item is in plain view: not stored out of sight, pending or in a pipe.</summary>
        public bool IsShown => Placement.Shown;

        /// <summary>What this peer last applied for the item; <see cref="ItemPlacementApplier"/> owns it.</summary>
        internal AppliedPlacement Placement { get; } = new();

        /// <summary>Server: <see cref="ItemLifecycle.ServerDelete"/> is taking this item off the network.</summary>
        [SingleWriter("SS3D.Systems.Inventory.Items.ItemLifecycle")]
        internal bool Deleting { get; set; }

        private bool _initialised = false;
        
        /// <summary>
        /// All colliders, related to the item, except of colliders, related to stored items
        /// </summary>
        private Collider[] _nativeColliders;
        /// <summary>
        /// All colliders, related to the item, except of colliders, related to stored items
        /// </summary>
        public Collider[] NativeColliders
        {
            get
            {
                if (_nativeColliders == null)
                {
                    _nativeColliders = GetNativeColliders();
                }
                return _nativeColliders;
            }
            set => _nativeColliders = value;
        }

        public ObjectAssetReference Asset
        {
            get => _asset;
            set
            {
                if (UnityEngine.Application.isPlaying)
                {
                    Log.Warning(this, "Field {fieldName} is being modified in runtime. This should not happen in normal conditions.", Logs.Generic, nameof(Asset));
                }
                _asset = value;
            }
        }

        public Item Prefab => Asset ? Assets.Get<Item>(Asset) : null;

        // IDragTarget: a loose item is dragged on a rope (ItemDrag); the dragger and its hand are set by ItemDrag on the server.
        public bool Dragged => _draggerObject.Value != null;

        /// <summary>Server: the body that last threw it, for what it lands in to name; null if none did, or once something holds it.</summary>
        public NetworkObject ThrownBy { get; set; }
        /// <summary>Server: something has held it since it was made: a hand, a container or a pipe. Set down again it still counts.</summary>
        public bool HasBeenHeld { get; private set; }
        public NetworkObject DraggerObject { get => _draggerObject.Value; internal set => _draggerObject.Value = value; }
        public HandSide DraggerHand { get => _draggerHand.Value; internal set => _draggerHand.Value = value; }
        public GameObject GetGameObject() => gameObject;
        public Vector3 FootprintPosition => transform.position;
        public bool ReachedByHand => true;
        public bool CanBeDraggedBy(Transform dragger) => _drag.CanBeDraggedBy(this, dragger, _rigidbody);
        public bool IsInStartCone(Transform dragger) => dragger != null && DragRules.IsInDragCone(dragger.position, dragger.forward, transform.position);

        public void ServerSetDrag(bool drag, Transform dragger, HandSide hand = HandSide.Right)
        {
            if (this.RefuseOnClient()) return;
            _drag.ServerSetDrag(this, drag, dragger, hand, _rigidbody);
            StartWork();
        }

        /// <summary>
        /// The floor pose: authored pitch/roll at yaw 0 (e.g. -90° X so long items lie on their side). It is serialized
        /// on the item, so an instance reads it directly whatever its current rotation.
        /// </summary>
        public Quaternion WorldRestRotation => Quaternion.Euler(_restRotation);

        /// <summary>The rotation the inventory icon renders the item at; the rest pose unless overridden.</summary>
        public Quaternion IconRotation => _overrideIconRotation ? Quaternion.Euler(_iconRotation) : WorldRestRotation;

        public bool OverridesIconRotation => _overrideIconRotation;

        /// <summary>
        /// True when the rest pose stands the item up on purpose; otherwise the editor audit expects it to lie flat
        /// (thinnest bounds axis vertical). Documents/architecture/systems/inventory.md.
        /// </summary>
        public bool RestsUpright => _restsUpright;

        /// <summary>
        /// Initialise this item fields. Can only be called once.
        /// </summary>
        public void Init(string itemName, float weight,  List<Trait> traits)
        {
            if (_initialised)
            {
                Log.Error(this, "Item already initialised, returning");
                return;
            }
            _name = itemName ?? string.Empty;
            _weight = weight;
            _traits.AddRange(traits);
            _initialised = true;
        }

        /// <summary>
        /// Renames an item whose one prefab stands for several things. Not replicated: each peer calls it from state it
        /// already has.
        /// </summary>
        public void Rename(string itemName) => _name = itemName;

        /// <summary>
        /// The sprite that is shown in the container slot
        /// </summary>
        public Sprite ItemSprite
        {
            get => InventorySprite();
            set => _sprite = value;
        }
        
        private readonly ItemRestScale _restScale = new();

        protected override void OnAwake()
        {
            base.OnAwake();
            _restScale.Record(transform);
            _draggerObject.OnChange += (previous, next, _) => DragRegistry.OnDraggerChanged(this, previous, next);
            // Every client, the host's included (a no-op there: the server applied it as it set it).
            _holder.OnChange += (_, _, asServer) =>
            {
                if (!asServer)
                {
                    ItemPlacementApplier.Apply(this);
                }
            };
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<Item>.Register(this);
            IsLive = true;
        }

        protected override void OnDisabled()
        {
            IsLive = false;
            SceneRegistry<Item>.Unregister(this);
            base.OnDisabled();
        }

        /// <summary>
        /// Sets the local scale so the item's world scale is its own again, whatever its parent's scale.
        /// Containers call it when an item leaves them.
        /// </summary>
        public void ApplyRestScale() => _restScale.Apply(transform);

        /// <summary>A parcel is sized by what is in it: that is the scale it takes back whenever it is let go of.</summary>
        public void SetRestScale(Vector3 scale) => _restScale.Set(scale);

        protected override void OnStart()
        {
            base.OnStart();

            foreach (Animator animator in GetComponents<Animator>())
            {
                animator.keepAnimatorStateOnDisable = true;
            }

            // Clients don't need to calculate physics for rigidbodies as this is handled by the server
            if (_rigidbody != null && IsClientOnlyInitialized)
            {
                _rigidbody.isKinematic = true;
            }

            _nativeColliders ??= GetNativeColliders();
        }

        /// <summary>
        /// Get all colliders, related to the item, except of colliders, related to stored items
        /// </summary>
        private Collider[] GetNativeColliders()
        {
            List<Collider> collidersToExcept = new();
            AttachedContainer[] containers = GetComponentsInChildren<AttachedContainer>(true);
            foreach (Item item in containers.SelectMany(container => container.Items))
            {
                collidersToExcept.AddRange(item.GetComponentsInChildren<Collider>(true));
            }

            // includeInactive: clothing may keep a folded child inactive until presentation applies;
            // root colliders must still participate in Freeze/Unfreeze.
            return GetComponentsInChildren<Collider>(true).Except(collidersToExcept).ToArray();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _traits.AddRange(_startingTraits);
            // Salvage and merges call SetStackCount after spawn, which overrides this.
            if (_initialStackCount > 1 && _stackCount.Value == 1)
            {
                _stackCount.Value = ItemStackRules.ClampCount(_initialStackCount, _maxStackSize);
            }
            if (_rigidbody != null) AtmosLooseBodies.Register(_rigidbody);
        }

        public override void OnStopServer()
        {
            if (_rigidbody != null) AtmosLooseBodies.Unregister(_rigidbody);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // An item leaves the network through ItemLifecycle.ServerDelete; a despawn of an untyped GameObject escapes the
            // analyzer (SS3D0009), so it is caught here. A server shutting down or a scene unloading despawns everything and is
            // left out.
            if (!Deleting && ServerManager != null && ServerManager.Started && gameObject.scene.isLoaded)
            {
                Log.Warning(this, "[ItemLifecycle] {item} was despawned without ItemLifecycle.ServerDelete", Logs.ServerOnly, name);
            }
#endif
            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ItemPlacementApplier.Apply(this);
        }

        public override void OnStopNetwork()
        {
            ItemPlacementApplier.Forget(this);
            DragRegistry.Forget(this);
            base.OnStopNetwork();
        }

        /// <summary>Enabled: a plain flag, false once destroyed too, as asking the engine costs more.</summary>
        internal bool IsLive { get; private set; }

        protected override void HandleInteractionBegun() => StartWork();

        /// <summary>Has <see cref="ItemSubSystem"/> call <see cref="Work"/> every frame until there is nothing left to do.</summary>
        private void StartWork()
        {
            if (SubSystems.TryGet(out ItemSubSystem items))
            {
                items.StartWork(this);
            }
        }

        /// <summary>
        /// Once a frame while an interaction or a drag is in progress, and not at all otherwise: a station's items lie still.
        /// Returns whether there is more to do.
        /// </summary>
        internal bool Work()
        {
            UpdateInteractions();

            // A dragged item is an ordinary rigidbody pulled by its rope (ItemDrag), so the support checks below still apply.
            _drag.Tick(this, Time.deltaTime);
            return HasInteractionsInProgress || _drag.InProgress;
        }

        /// <summary>Server: keeps a loose item in the station and its gravity right, a few times a second (<see cref="ItemSubSystem"/>).</summary>
        internal void ServerCheckSupport()
        {
            if (IsServerInitialized)
            {
                _physics.ServerCheckSupport(this, _rigidbody);
            }
        }

        /// <summary>Server: <see cref="SetHolder"/> put it somewhere, maybe where it already was.</summary>
        protected virtual void HandleServerHolderSet() { }

        /// <summary>
        /// Loose items follow the same zero-g rule as ragdolls: gravity only over floor support.
        /// Unknown support (no map yet / AOI lag) leaves the current setting alone.
        /// </summary>
        public static bool? UseGravityForSupport(HumanoidSupportState support) => ItemPhysics.UseGravityForSupport(support);

        [ServerOrClient]
        private Sprite InventorySprite()
        {
            if (_sprite == null)
            {
                _sprite = GenerateIcon();
            }
            return _sprite;
        }

        /// <summary>
        /// Destroys this item
        /// </summary>
        public void Delete()
        {
            if (this.RefuseOnClient()) return;
            ItemLifecycle.ServerDelete(this);
        }

        /// <summary>
        /// Stored or in a pipe (<see cref="ItemPlacementApplier"/>): no physics and no colliders. On a client the body is
        /// kinematic anyway, as the server simulates.
        /// </summary>
        [ServerOrClient]
        internal void Freeze()
        {
            ItemPhysics.Stop(_rigidbody);
            ToggleCollider(false);
            _restScale.ApplyIfLoose(transform);
        }

        /// <summary>
        /// Loose again: colliders back on every peer, and on the server physics unless a hold keeps it in place. The host's
        /// own pass over the same holder lands here too and keeps the hold.
        /// </summary>
        [ServerOrClient]
        internal void Unfreeze()
        {
            ServerApplyHolds();
            ToggleCollider(true);
        }

        /// <summary>Replicated: a hold keeps this loose item in place (<see cref="ItemHolds"/>). Clients read it, as only the server simulates.</summary>
        public bool Anchored => _anchored.Value;

        /// <summary>Server: the holds on this item now.</summary>
        public ItemHolds Holds => _physics.Holds;

        /// <summary>Server: sets or lets go of <paramref name="hold"/>; physics follows at once. Only the hold's owner calls it.</summary>
        [SingleWriter("SS3D.Systems.StructuralDamage.TimedCharge", "SS3D.Systems.StructuralDamage.SyndicateBomb",
            "SS3D.Systems.Furniture.Nuke", "SS3D.Systems.Inventory.Items.ItemLifecycle",
            "SS3D.Systems.Furniture.Disposal.DisposalConstruct")]
        public void ServerSetHold(ItemHolds hold, bool held)
        {
            if (this.RefuseOnClient()) return;
            if (_physics.SetHold(hold, held))
            {
                _anchored.Value = _physics.Holds != ItemHolds.None;
                ServerApplyHolds();
            }
        }

        /// <summary>
        /// Server: sends a loose, unheld item flying (a throw, an aimed drop, a gib); an authored-kinematic one turns
        /// physical first. False when something holds it.
        /// </summary>
        public bool ServerLaunch(Vector3 velocity, Vector3 spin, bool continuous = false)
        {
            if (this.RefuseOnClient()) return false;
            return _holder.Value.Kind == HolderKind.None && _physics.Launch(this, _rigidbody, velocity, spin, continuous);
        }

        private void ServerApplyHolds()
        {
            // The rigidbody first: an item with none needn't ask, and an offline one (EditMode) can't.
            if (_rigidbody != null && IsServerInitialized)
            {
                _physics.Apply(this, _rigidbody, _holder.Value.Kind != HolderKind.None);
            }
        }

        /// <summary>
        /// Enable or disable all colliders related to the item. Does not touch any colliders that would belong to stored items (if there are any).
        /// TODO : might want to replace GetComponentsInChildren with a manual setup of the container list.
        /// </summary>
        [ServerOrClient]
        protected virtual void ToggleCollider(bool isEnable)
        {
            foreach (Collider collider in NativeColliders) 
            { 
                collider.enabled = isEnable;
            }
        }
        
        public virtual IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            // Pickup needs an empty hand; Add to stack is for the matching stack in hand. Drag (Ctrl+click), Shove (F, Harm)
            // and Drop on your own drag come after those, on a loose item: a plain click still picks the item up.
            return ItemShove.Append(this, OpenStorage.InteractionsOn(this, _drag.CreateInteraction(this, interactionEvent), interactionEvent));
        }

        // this creates the base interactions for an item, in this case, the drop interaction
        public override void CreateSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            base.CreateSourceInteractions(targets, interactions, context);
            interactions.Add(InteractionEntry.SourceOnly(DropInteraction.For(context)));

            // Improvised melee for any held item without a dedicated weapon profile.
            if (TryGetComponent(out MeleeWeaponItemExtension _)
                || TryGetComponent(out RangedWeaponItemExtension _))
            {
                return;
            }

            var improvisedHit = new MeleeHitInteraction(MeleeWeaponProfile.ImprovisedFor(this));
            if (!improvisedHit.CanStartSwing(this))
            {
                return;
            }

            foreach (IInteractionTarget target in targets)
            {
                if (target is not IGameObjectProvider provider)
                {
                    continue;
                }

                Entity entity = provider.GameObject.GetComponentInParent<Entity>();
                if (entity == null || entity.GetComponentInChildren<HumanHealthController>() == null)
                {
                    continue;
                }

                interactions.Add(new InteractionEntry(target, improvisedHit));
            }
        }

        /// <summary>
        /// Checks if the item is currently stored in a container
        /// </summary>
        [ServerOrClient]
        public bool IsInContainer()
        {
            return _holder.Value.Kind == HolderKind.Container;
        }

        /// <summary>
        /// Describe this item properties.
        /// </summary>
        [ServerOrClient]
        public string Describe()
        {
            string traits = "";
            foreach (Trait trait in _traits)
            {
                traits += trait.Name + " ";
            }
            return $"{Name}, weight = {_weight}, traits = {traits}, held by {_holder.Value}";
        }

        /// <summary>
        /// Checks if the item has a specific trait
        /// </summary>
        [ServerOrClient]
        public bool HasTrait(Trait trait)
        {
            if (trait == null)
            {
                return false;
            }

            // SyncList traits on clients are CreateInstance copies — match Name+Category, not refs.
            foreach (Trait owned in _traits)
            {
                if (owned == null)
                {
                    continue;
                }

                if (owned == trait || (owned.Name == trait.Name && owned.Category == trait.Category))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Server (or offline): what holds the item now. The server puts it there at once (reach, hit zones and line of
        /// sight see the parent), and every client from the replicated holder.
        /// </summary>
        [SingleWriter("SS3D.Systems.Inventory.Containers.AttachedContainer", "SS3D.Systems.Inventory.Items.ItemLifecycle",
            "SS3D.Systems.Furniture.Disposal.DisposalSubSystem")]
        public void SetHolder(ItemHolder holder)
        {
            if (NetworkObject != null && NetworkObject.IsSpawned && !IsServerInitialized)
            {
                Log.Warning(this, "A client tried to set the holder of {item}", Logs.Generic, name);
                return;
            }

            _holder.Value = holder;
            if (holder.Kind != HolderKind.None)
            {
                // Held, stored or piped, it is no longer a throw in flight, whoever sent it.
                ThrownBy = null;
                HasBeenHeld = true;
            }

            if (holder.Kind != HolderKind.None && _physics.SetHold(_physics.Holds, false))
            {
                // Stored or piped, nothing holds it in the world any more.
                _anchored.Value = false;
            }

            ItemPlacementApplier.Apply(this);
            HandleServerHolderSet();
        }

        /// <summary>Server: sends the holder again, for a container that spawned after the item was stored in it.</summary>
        internal void ServerResendHolder()
        {
            if (this.RefuseOnClient()) return;
            _holder.DirtyAll();
        }

        /// <summary>
        /// Whether this item and <paramref name="other"/> are the same stackable definition and could
        /// share one stack. Does not check remaining capacity — see AttachedContainer's merge logic.
        /// </summary>
        [ServerOrClient]
        public bool CanMergeWith(Item other)
        {
            return IsStackable
                && other != null
                && other.IsStackable
                && Asset != null
                && other.Asset != null
                && Asset.Equals(other.Asset);
        }

        public void SetStackCount(int count)
        {
            if (this.RefuseOnClient()) return;
            _stackCount.Value = ItemStackRules.ClampCount(count, _maxStackSize);
        }

        /// <summary>
        /// Spends <paramref name="amount"/> units of this stack. Deletes the item when the stack is used up.
        /// Returns false and spends nothing when the stack holds fewer.
        /// </summary>
        public bool TryConsume(int amount)
        {
            if (this.RefuseOnClient()) return false;
            if (!ItemStackRules.TryResolveConsume(_stackCount.Value, amount, out int remaining, out bool deleteItem))
            {
                return false;
            }

            if (deleteItem)
            {
                Delete();
                return true;
            }

            _stackCount.Value = remaining;
            return true;
        }

        /// <summary>
        /// Sprite for Main HUD / storage slots. Hands and world use the default (folded for clothing).
        /// Equipment-doll worn slots pass <paramref name="preferWornShape"/>.
        /// </summary>
        [ServerOrClient]
        public Sprite GetHudSprite(bool preferWornShape = false)
        {
            if (preferWornShape && TryGetComponent(out ClothingItemPresentation clothingPresentation))
            {
                Sprite worn = clothingPresentation.GetWornHudSprite(this);
                if (worn != null)
                {
                    return worn;
                }
            }

            return ItemSprite;
        }

        // Generate preview of the same object, but without stored items. The game uses 128 px; the icon baker asks for more.
        [ServerOrClient]
        public Sprite GenerateIcon(bool useWornShapedForm = false, int size = 128)
        {
#if UNITY_SERVER
            // Icon generation renders a camera to produce a preview texture, which is unavailable and
            // unnecessary on a dedicated server (no shaders are included in the build for it to use).
            return null;
#else
            // Same for headless / -nographics clients (multiplayer harness): NullGfxDevice cannot
            // run RuntimePreviewGenerator without URP GraphicsBuffer/Blitter exceptions.
            if (UnityEngine.Application.isBatchMode
                || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return null;
            }

            Quaternion previousPreviewRotation = RuntimePreviewGenerator.PreviewRotation;
            RuntimePreviewGenerator.PreviewRotation = useWornShapedForm ? WorldRestRotation : IconRotation; // worn: the camera frames the folded form only

            // Find stored items
            AttachedContainer[] containers = GetComponentsInChildren<AttachedContainer>();
            // If stored items are found, temporarily set their parents to null,
            // so IconPreviewGenerator won't generate stored items
            Dictionary<Transform, Transform> storedItemsWithParents = new Dictionary<Transform, Transform>();
            Transform previewObject = null;
            Sprite icon = null;
            try
            {
                foreach (AttachedContainer attachedContainer in containers)
                {
                    IEnumerable<Item> storedItems = attachedContainer.Items;
                    foreach (Item item in storedItems)
                    {
                        Transform itemTransform = item.transform;
                        storedItemsWithParents.Add(itemTransform, itemTransform.parent);
                    }
                }
                foreach (Transform storedItem in storedItemsWithParents.Keys)
                {
                    storedItem.parent = null;
                }

                // Stay in a loaded scene until bake finishes. HideAndDontSave makes
                // scene.IsValid() false, so RuntimePreviewGenerator re-clones; ClothingItemPresentation.Awake
                // then ApplyWorldForm and a worn bake becomes the folded pile again.
                previewObject = Instantiate(transform, null, false);
                previewObject.GetComponent<Item>().PrepareIconClone(useWornShapedForm);

                try
                {
                    // Bright full-toon ObjectIcon — not live half-toon world mats.
                    Texture2D texture = IconPreviewGenerator.Generate(previewObject, size, size);
                    if (texture == null)
                    {
                        Log.Warning(this, "Can't generate icon for " + name + ".");
                        icon = null;
                    }
                    else
                    {
                        icon = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                            new Vector2(0.5f, 0.5f), 100);
                        icon.name = transform.name;
                    }
                }
                catch (NullReferenceException)
                {
                    Log.Warning(this, "Can't generate icon for " + name + ".");
                    icon = null;
                }
            }
            finally
            {
                RuntimePreviewGenerator.PreviewRotation = previousPreviewRotation;
                if (previewObject != null)
                {
                    previewObject.gameObject.Dispose(false);
                }
                foreach (KeyValuePair<Transform, Transform> storedItemWithParent in storedItemsWithParents)
                {
                    storedItemWithParent.Key.parent = storedItemWithParent.Value;
                }
            }

            return icon;
#endif
        }

        /// <summary>
        /// Sets up a throwaway clone of this item to render as its icon: no outline shells, flames out, clothing in one form, renderers
        /// on. <see cref="GenerateIcon"/> and the Item Icon Baker's studio both call it, so their icons can't drift apart.
        /// </summary>
        [ServerOrClient]
        public void PrepareIconClone(bool useWornShapedForm)
        {
            SS3D.Systems.Interactions.InteractionOutlineView.DestroyShells(transform);
            ClothingItemPresentation presentation = GetComponent<ClothingItemPresentation>();
            if (presentation != null)
            {
                presentation.PrepareIconPreview(useWornShapedForm);
            }

            ItemPlacementApplier.ShowCopy(this, wornForm: useWornShapedForm && presentation != null);
        }

        /// <summary>
        /// Add a new trait to this and sync it
        /// </summary>
        public void AddTrait(Trait trait)
        {
            if (this.RefuseOnClient()) return;
            if (_traits.Contains(trait))
            {
                Log.Warning(this, "item already contains trait {trait}", Logs.Generic, trait.Name);
                return;
            }
            _traits.Add(trait);
        }

        #endregion

        #region Editor
#if UNITY_EDITOR
        /// <summary>A newly added Item takes its rest pose from the root rotation it was authored at.</summary>
        protected override void Reset()
        {
            base.Reset();
            _restRotation = transform.localEulerAngles;
        }

        /// <summary>The hold gizmo, in Prefab mode: <see cref="ItemHoldGizmo"/>.</summary>
        private void OnDrawGizmos() => ItemHoldGizmo.Draw(this);
#endif
        #endregion
    }
}
