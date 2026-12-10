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
using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Inventory.Containers;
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
    public class Item : InteractionSource, IInteractionTarget, IWorldObjectAsset, ISetupRecordRoot, IDragTarget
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

        /// <summary>
        /// How often a loose server-simulated item re-checks floor support to decide whether it
        /// should fall. Items rest for long stretches, so this does not need to run per frame.
        /// </summary>
        private const float SupportCheckInterval = 0.25f;

        private float _nextSupportCheckTime;

        private Sprite _sprite;

        [Header("Attachment settings")]

        [Tooltip("a point we use to know how the item should be oriented when held in a hand")]
        public Transform AttachmentPoint;

        [Tooltip("same point but for the left hand, in cases where it's needed")]
        public Transform AttachmentPointAlt;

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

        /// <summary>
        /// Where the item is stored
        /// </summary>
        private readonly SyncVar<AttachedContainer> _container = new();

        /// <summary>The body dragging this item on a rope, and the rope's hand: replicated so every peer's <see cref="DragRegistry"/> knows who drags what.</summary>
        private readonly SyncVar<NetworkObject> _draggerObject = new();
        private readonly SyncVar<HandSide> _draggerHand = new();
        /// <summary>Dragging this item on a rope, on physics: <see cref="ItemDrag"/>, which the <see cref="IDragTarget"/> members forward to.</summary>
        private readonly ItemDrag _drag = new();

        public string Name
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

        public SizeClass SizeClass => _sizeClass;

        /// <summary>No hand, slot or container takes this item; it moves only by dragging or physics.</summary>
        public bool TooHeavyToLift => _tooHeavyToLift;

        /// <summary>
        /// False for a prefab asset. When the server despawns an item in the tick it changed a SyncList holding it,
        /// FishNet writes the item's PrefabId and the host's client reads back the prefab asset itself.
        /// </summary>
        public bool IsSceneInstance => gameObject.scene.IsValid();

        public int MaxStackSize => _maxStackSize;

        public bool IsStackable => _maxStackSize > 1;

        public int StackCount => _stackCount.Value;

        public int InitialStackCount => _initialStackCount;

        public ReadOnlyCollection<Trait> Traits => ((List<Trait>) _traits.Collection).AsReadOnly();

        /// <summary>
        /// Where the item is stored
        /// </summary>
        public AttachedContainer Container => _container.Value;

        /// <summary>
        /// On this peer, the container whose add callback last took the item in (hid, froze and parented it).
        /// <see cref="Container"/> is server-only, and on a client the two containers' callbacks for one move
        /// arrive in either order, so a late remove from the old container checks this before undoing anything.
        /// </summary>
        public AttachedContainer LocalHolder { get; internal set; }

        /// <summary>
        /// On this peer, the containers whose add callback ran for the item without a remove since, oldest first.
        /// A quick round trip (hand → shoe slot → hand) can replay on a client as hand remove, hand add, slot add,
        /// slot remove; the slot's late remove then hands the item back to the hand instead of dropping it.
        /// </summary>
        internal List<AttachedContainer> LocalHolders { get; } = new();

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
        public NetworkObject DraggerObject { get => _draggerObject.Value; internal set => _draggerObject.Value = value; }
        public HandSide DraggerHand { get => _draggerHand.Value; internal set => _draggerHand.Value = value; }
        public GameObject GetGameObject() => gameObject;
        public Vector3 FootprintPosition => transform.position;
        public bool ReachedByHand => true;
        public bool CanBeDraggedBy(Transform dragger) => _drag.CanBeDraggedBy(this, dragger, _rigidbody);
        public bool IsInStartCone(Transform dragger) => dragger != null && DragRules.IsInDragCone(dragger.position, dragger.forward, transform.position);

        [Server]
        public void ServerSetDrag(bool drag, Transform dragger, HandSide hand = HandSide.Right) => _drag.ServerSetDrag(this, drag, dragger, hand, _rigidbody);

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
        /// The sprite that is shown in the container slot
        /// </summary>
        public Sprite ItemSprite
        {
            get => InventorySprite();
            set => _sprite = value;
        }
        
        /// <summary>
        /// The item's own scale, from its prefab. Hands sit under the character's armature, which the
        /// height morph scales by 0.88–1.12. Attaching keeps the item's local scale (so held and worn
        /// gear scales with the body) and detaching keeps its world scale, so without a reset every
        /// pickup and drop multiplied the item by the holder's height.
        /// </summary>
        private Vector3 _restScale = Vector3.one;

        protected override void OnAwake()
        {
            base.OnAwake();
            _restScale = transform.localScale;
            _draggerObject.OnChange += (previous, next, _) => DragRegistry.OnDraggerChanged(this, previous, next);
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<Item>.Register(this);
            Ticks = true;
        }

        protected override void OnDisabled()
        {
            Ticks = false;
            SceneRegistry<Item>.Unregister(this);
            base.OnDisabled();
        }

        /// <summary>
        /// Sets the local scale so the item's world scale is its own again, whatever its parent's scale.
        /// Containers call it when an item leaves them.
        /// </summary>
        public void ApplyRestScale()
        {
            Transform parent = transform.parent;
            if (parent == null)
            {
                transform.localScale = _restScale;
                return;
            }

            Vector3 parentScale = parent.lossyScale;
            transform.localScale = new Vector3(
                SafeDivide(_restScale.x, parentScale.x),
                SafeDivide(_restScale.y, parentScale.y),
                SafeDivide(_restScale.z, parentScale.z));
        }

        private static float SafeDivide(float value, float divisor) =>
            Mathf.Approximately(divisor, 0f) ? value : value / divisor;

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
            base.OnStopServer();
        }

        public override void OnStopNetwork()
        {
            DragRegistry.Forget(this);
            base.OnStopNetwork();
        }

        /// <summary>
        /// Enabled, so it ticks. A plain flag (false once destroyed too), as asking the engine about every item each frame
        /// costs more.
        /// </summary>
        internal bool Ticks { get; private set; }

        /// <summary>
        /// Once a frame while enabled, from <see cref="ItemSubSystem"/>: one loop over every item, as Unity calling an Update
        /// on each cost more than what it did there.
        /// </summary>
        internal virtual void Tick()
        {
            UpdateInteractions();

            // A dragged item is an ordinary rigidbody pulled by its rope (ItemDrag), so the support checks below still apply.
            if (_drag.InProgress)
            {
                _drag.Tick(this, Time.deltaTime);
            }

            // The timer first: it turns most of a station's items away each frame, and asking a rigidbody costs more.
            float now = Time.time;
            if (now < _nextSupportCheckTime || !IsServerInitialized || _rigidbody == null || _rigidbody.isKinematic)
            {
                return;
            }

            _nextSupportCheckTime = now + SupportCheckInterval;
            KeepInStation();
            ApplySupportGravity();
        }

        /// <summary>A loose item above the ceiling or below the deck goes back onto the nearest floor.</summary>
        [Server]
        private void KeepInStation()
        {
            Vector3 position = transform.position;
            if (!StationBoundsRescue.IsOutOfBounds(position)
                || !StationBoundsRescue.TryGetRescuePosition(position, out Vector3 rescue))
            {
                return;
            }

            StationBoundsRescue.LogRescue(this, position, _rigidbody.linearVelocity, rescue);
            _rigidbody.linearVelocity = Vector3.zero;
            _rigidbody.angularVelocity = Vector3.zero;
            ItemUtility.Place(this, rescue, transform.rotation);
        }

        /// <summary>
        /// Loose items follow the same zero-g rule as ragdolls: gravity only over floor support.
        /// Unknown support (no map yet / AOI lag) leaves the current setting alone.
        /// </summary>
        public static bool? UseGravityForSupport(HumanoidSupportState support) => support switch
        {
            HumanoidSupportState.Supported => true,
            HumanoidSupportState.Unsupported => false,
            _ => null,
        };

        [Server]
        private void ApplySupportGravity()
        {
            bool? useGravity = UseGravityForSupport(HumanoidSpaceSupport.GetSupportAt(transform.position));
            if (!useGravity.HasValue || _rigidbody.useGravity == useGravity.Value)
            {
                return;
            }

            if (!useGravity.Value)
            {
                // Do not carry deck-settling fall speed into zero-g drift.
                Vector3 velocity = _rigidbody.linearVelocity;
                velocity.y = 0f;
                _rigidbody.linearVelocity = velocity;
            }

            _rigidbody.useGravity = useGravity.Value;
        }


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
        [Server]
        public void Delete()
        {
            // A loose item (dropped, thrown, map-placed) has no container to leave.
            if (Container != null)
            {
                Container.RemoveItem(this);
            }

            if (GameObject != null)
            {
                ServerManager.Despawn(GameObject);
            }
        }

        /// <summary>
        /// Freezes the item, making it not move or collide
        /// </summary>
        [ServerOrClient]
        public void Freeze()
        {
            if (_rigidbody != null)
            {
                // Clients keep items kinematic (server simulates). Setting velocity on a
                // kinematic body warns every SyncList add — only clear when physics is live.
                if (!_rigidbody.isKinematic)
                {
                    _rigidbody.linearVelocity = Vector3.zero;
                    _rigidbody.angularVelocity = Vector3.zero;
                }

                _rigidbody.isKinematic = true;
            }
            ToggleCollider(false);
        }

        /// <summary>
        /// Unfreezes the item, restoring normal functionality
        /// </summary>
        [ServerOrClient]
        public void Unfreeze()
        {
            if (_rigidbody != null)
            {
                if (IsServerInitialized)
                {
                    _rigidbody.isKinematic = false;
                    // Take effect on the first physics step, before the item can start falling
                    // through deep space; Update's throttled check keeps it current afterwards.
                    ApplySupportGravity();
                    _nextSupportCheckTime = Time.time + SupportCheckInterval;
                }
            }
            ToggleCollider(true);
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
        
        /// <summary>
        /// Removes any interaction outline shells (added by <see cref="SS3D.Systems.Interactions.InteractionOutlineView"/>)
        /// from a preview clone, so they can't leak into generated icons.
        /// Must DestroyImmediate: Coimbra Dispose → Destroy is end-of-frame, but the preview camera
        /// renders in this frame while hover shells are still enabled.
        /// </summary>
        private static void RemoveInteractionOutlines(Transform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                Transform child = root.GetChild(i);
                if (child.name == SS3D.Systems.Interactions.InteractionOutlineView.OutlineObjectName)
                {
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
                    continue;
                }

                RemoveInteractionOutlines(child);
            }
        }

        /// <param name="visible">Should the item be visible</param>
        [ServerOrClient]
        public void SetVisibility(bool visible)
        {
            // Re-assert folded world form before enabling renderers so unequip/drop shows the pile,
            // not the body-shaped child (ClothingItemPresentation / ClothesDisplayer).
            if (visible && TryGetComponent(out ClothingItemPresentation clothingPresentation))
            {
                clothingPresentation.ApplyWorldForm();
            }

            // TODO: Make this handle multiple renderers, with different states
            Renderer[] renderers = GetComponentsInChildren<Renderer>();
            foreach (Renderer childRenderer in renderers)
            {
                // Interaction outline shells manage their own visibility (see InteractionOutlineView);
                // toggling them here would leave them stuck visible when the outline is meant to be hidden.
                if (SS3D.Systems.Interactions.InteractionOutlineView.IsOutlineRenderer(childRenderer))
                {
                    continue;
                }

                // Hiding takes everything stored inside along. Showing must not: stored items sit at their
                // container's position, so re-enabling them piled every nested toolbox's contents on top
                // of the dropped one. They come back below only if their container shows its items.
                if (visible && childRenderer.GetComponentInParent<Item>() != this)
                {
                    continue;
                }

                childRenderer.enabled = visible;
                // FishNet's host view range also writes Renderer.enabled: an item cached as visible at spawn
                // came back on inside its locker or medkit when the host walked into range. It never touches
                // forceRenderingOff, so that is what keeps a stored item hidden (TileUnderfloorVisibility does
                // the same for cover-hidden tiles). RendererHiding keeps the field of view from clearing it.
                RendererHiding.Set(childRenderer, RendererHiding.Reason.Stored, !visible);
            }

            if (!visible)
            {
                return;
            }

            foreach (AttachedContainer container in GetComponentsInChildren<AttachedContainer>())
            {
                if (container.HideItems || container.GetComponentInParent<Item>() != this)
                {
                    continue;
                }

                foreach (Item storedItem in container.Items)
                {
                    if (storedItem != null)
                    {
                        storedItem.SetVisibility(true);
                    }
                }
            }
        }

        public bool IsVisible()
        {
            // TODO: Make this handle multiple renderers
            Renderer component = GetComponent<Renderer>();
            return component != null && component.enabled && !RendererHiding.IsHidden(component, RendererHiding.Reason.Stored);
        }

        public virtual IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            // Pickup needs an empty hand; Add to stack is for the matching stack already in hand. Drag (Ctrl+click) is
            // offered on a loose item, and Drop on your own drag, after those: a plain click still picks the item up.
            IInteraction drag = _drag.CreateInteraction(this, interactionEvent);
            return drag == null
                ? new IInteraction[] { new PickupInteraction { Icon = null }, new StackPickupInteraction() }
                : new IInteraction[] { new PickupInteraction { Icon = null }, new StackPickupInteraction(), drag };
        }

        // this creates the base interactions for an item, in this case, the drop interaction
        public override void CreateSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            base.CreateSourceInteractions(targets, interactions, context);
            interactions.Add(InteractionEntry.SourceOnly(new DropInteraction()));

            // Improvised melee for any held item without a dedicated weapon profile.
            if (TryGetComponent(out MeleeWeaponItemExtension _)
                || TryGetComponent(out RangedWeaponItemExtension _))
            {
                return;
            }

            var improvisedHit = new MeleeHitInteraction(MeleeWeaponProfile.Improvised);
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
        /// <returns></returns>
        [ServerOrClient]
        public bool IsInContainer()
        {
            return _container.Value != null;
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
            return $"{Name}, weight = {_weight}, traits = {traits}, container is {_container.Value?.ContainerName}";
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
        /// Modify the container of this item, can pass null to make this item not depending on any container.
        /// </summary>
        [Server]
        public void SetContainer(AttachedContainer newContainer)
        {
            _container.Value = newContainer;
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

        [Server]
        public void SetStackCount(int count)
        {
            _stackCount.Value = ItemStackRules.ClampCount(count, _maxStackSize);
        }

        /// <summary>
        /// Spends <paramref name="amount"/> units of this stack. Deletes the item when the stack is used up.
        /// Returns false and spends nothing when the stack holds fewer.
        /// </summary>
        [Server]
        public bool TryConsume(int amount)
        {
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
        /// Sets up a throwaway clone of this item to render as its icon: no outline shells, clothing in one form, renderers
        /// on. <see cref="GenerateIcon"/> and the Item Icon Baker's studio both call it, so their icons can't drift apart.
        /// </summary>
        [ServerOrClient]
        public void PrepareIconClone(bool useWornShapedForm)
        {
            RemoveInteractionOutlines(transform);
            ClothingItemPresentation presentation = GetComponent<ClothingItemPresentation>();
            if (presentation != null)
            {
                presentation.PrepareIconPreview(useWornShapedForm);
            }

            if (!useWornShapedForm || presentation == null)
            {
                SetVisibility(true);
                return;
            }

            // Not SetVisibility (it re-applies the folded form): worn children start disabled, a stored item's clone hidden.
            presentation.ApplyWornShapedForm();
            foreach (Renderer childRenderer in GetComponentsInChildren<Renderer>(true))
            {
                if (!SS3D.Systems.Interactions.InteractionOutlineView.IsOutlineRenderer(childRenderer))
                {
                    childRenderer.enabled = true;
                    childRenderer.forceRenderingOff = false;
                }
            }
        }

        /// <summary>
        /// Add a new trait to this and sync it
        /// </summary>
        [Server]
        public void AddTrait(Trait trait)
        {
            if (_traits.Contains(trait))
            {
                Log.Warning(this, "item already contains trait {trait}", Logs.Generic, trait.Name);
                return;
            }
            _traits.Add(trait);
        }

        /// <summary>
        /// Remove a trait from this item.
        /// </summary>
        [Server]
        public void RemoveTraits(Trait trait)
        {
             _traits.Remove(trait);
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
