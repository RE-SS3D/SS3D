using System.Collections.Generic;
using DG.Tweening;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Construction;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The crate an approved order arrives in (cargo.md §5): an <see cref="Item"/> too heavy to lift, dragged
    /// where it is wanted, that holds the pack's contents in its storage. It starts closed and its storage is
    /// shut while it is: a plain crate is pried open with a crowbar, a locked one opens for an ID with the pack's
    /// lock access (the ID check is <see cref="IdAccessSubSystem.CheckAccess"/>, as the locker's). Examine reads
    /// the manifest and whether it is sealed, locked or open.
    /// </summary>
    /// <remarks>
    /// Storage rides on the <see cref="IStorageAccessGate"/> the way a locker's does: the container's own Store and
    /// View interactions come from its <c>ContainerInteractive</c> and hide themselves while the gate is shut.
    /// Built by <c>SupplyCrateSetup</c>.
    /// </remarks>
    public sealed class SupplyCrate : InteractionTargetNetworkBehaviour, IStorageAccessGate, IExamineContentProvider
    {
        /// <summary>Seconds a crowbar takes to pry the lid off.</summary>
        public const float PrySeconds = 3f;

        private const float LidSeconds = 0.4f;

        /// <summary>Contents that do not fit the crate's grid are set down this far to its side.</summary>
        private const float OverflowDistance = 0.9f;

        [SerializeField]
        [Tooltip("The crate's storage. Found among the children when empty.")]
        private AttachedContainer _storage;

        [SerializeField]
        [Tooltip("Draws the crate body (the root's mesh). Swapped for the secure body on a locked crate.")]
        private MeshFilter _body;

        [SerializeField]
        private Transform _lid;

        [SerializeField]
        [Tooltip("The lid's mesh, swapped for the secure lid on a locked crate.")]
        private MeshFilter _lidMesh;

        [SerializeField]
        private Mesh _secureBodyMesh;

        [SerializeField]
        private Mesh _secureLidMesh;

        [SerializeField]
        [Tooltip("Latch plate of a plain crate.")]
        private GameObject _latch;

        [SerializeField]
        [Tooltip("Keypad plate of a locked crate.")]
        private GameObject _idLock;

        [SerializeField]
        [Tooltip("The lid's local pose once open.")]
        private Vector3 _lidOpenPosition;

        [SerializeField]
        private Vector3 _lidOpenEuler = new(-110f, 0f, 0f);

        [SyncVar(OnChange = nameof(OnOpenChanged))]
        private bool _open;

        // AccessLevel's bits; 0 is a plain crate. An int because every level fits and SyncVar needs no enum writer.
        [SyncVar(OnChange = nameof(OnLockChanged))]
        private int _lockAccess;

        [SyncVar]
        private int _orderId;

        [SyncVar]
        private string _packName = string.Empty;

        [SyncVar]
        private string _manifest = string.Empty;

        private Vector3 _lidClosedPosition;
        private Quaternion _lidClosedRotation = Quaternion.identity;
        private Mesh _plainBodyMesh;
        private Mesh _plainLidMesh;
        private IInteraction[] _interactions;

        public bool IsOpen => _open;

        /// <summary>True for a crate sealed with an ID lock rather than a latch.</summary>
        public bool IsLocked => _lockAccess != 0;

        public AccessLevel LockAccess => (AccessLevel)(ulong)_lockAccess;

        public int OrderId => _orderId;

        public string PackName => _packName;

        /// <summary>The printed manifest ("2× Medkit, 1× Health Scanner"); empty until the crate is packed.</summary>
        public string Manifest => _manifest;

        /// <inheritdoc />
        public bool AllowsStorageAccess => _open;

        protected override void OnAwake()
        {
            base.OnAwake();
            if (_storage == null)
            {
                _storage = GetComponentInChildren<AttachedContainer>(true);
            }

            if (_lid != null)
            {
                _lidClosedPosition = _lid.localPosition;
                _lidClosedRotation = _lid.localRotation;
            }

            _plainBodyMesh = _body != null ? _body.sharedMesh : null;
            _plainLidMesh = _lidMesh != null ? _lidMesh.sharedMesh : null;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyLockVisual();
            ApplyLid(false);
        }

        /// <summary>
        /// Server: packs the crate for <paramref name="pack"/>: its manifest and lock, and its contents in the
        /// storage. What the grid cannot take is set down beside the crate rather than lost.
        /// </summary>
        [Server]
        public void ServerPack(SupplyPack pack, int orderId)
        {
            if (pack == null)
            {
                return;
            }

            _orderId = orderId;
            _packName = pack.Name ?? string.Empty;
            _manifest = SupplyManifest.Describe(pack);
            _lockAccess = (int)(ulong)pack.LockAccess;
            _open = false;

            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                Debug.LogWarning($"Supply crate for order #{orderId}: no item subsystem to pack it with", this);
                return;
            }

            int overflow = 0;
            foreach (ObjectAssetReference reference in pack.Contents)
            {
                if (reference == null || string.IsNullOrEmpty(reference.Id))
                {
                    continue;
                }

                Item packed = _storage != null ? items.SpawnItemInContainer(reference.Id, _storage) : null;
                if (packed != null)
                {
                    continue;
                }

                Vector3 beside = transform.position + (transform.right * (OverflowDistance + (0.15f * overflow))) + (Vector3.up * 0.1f);
                items.SpawnItemAtRest(reference.Id, beside, transform.eulerAngles.y);
                overflow++;
            }

            if (overflow > 0)
            {
                Debug.LogWarning($"Supply crate for order #{orderId} ({pack.Name}): {overflow} item(s) did not fit and were set down beside it", this);
            }
        }

        /// <summary>Server: lifts the lid. False when it is already open.</summary>
        [Server]
        public bool ServerOpen()
        {
            if (_open)
            {
                return false;
            }

            _open = true;
            return true;
        }

        /// <summary>Server: opens a locked crate for an ID with its lock access. False without the access.</summary>
        [Server]
        public bool ServerTryUnlock(HumanInventory inventory)
        {
            if (_open || !IsLocked || inventory == null || !SubSystems.TryGet(out IdAccessSubSystem idAccess))
            {
                return false;
            }

            if (!idAccess.CheckAccess(inventory, new AccessMask(LockAccess), GetComponent<IAuthLogDevice>()).Passed)
            {
                return false;
            }

            _open = true;
            return true;
        }

        /// <summary>Server: shuts the lid, closing any storage panel showing the crate. A locked crate locks again.</summary>
        [Server]
        public bool ServerClose()
        {
            if (!_open)
            {
                return false;
            }

            _open = false;
            CloseStorageUIs();
            return true;
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[] { new PryInteraction(this), new UnlockInteraction(this), new CloseInteraction(this) };

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_open)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.Open, ExamineCargoKeys.OpenFallback)));
            }
            else if (IsLocked)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.Locked, ExamineCargoKeys.LockedFallback, LockAccess)));
            }
            else
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.Sealed, ExamineCargoKeys.SealedFallback)));
            }

            if (_orderId > 0)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.Order, ExamineCargoKeys.OrderFallback, _orderId, _packName)));
            }

            if (!string.IsNullOrEmpty(_manifest))
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.Manifest, ExamineCargoKeys.ManifestFallback, _manifest)));
            }
        }

        /// <summary>
        /// Server: closes the storage panel of every <see cref="ContainerViewer"/> still showing this crate's
        /// containers, so no panel outlives the lid (as <c>Locker.CloseStorageUIs</c>).
        /// </summary>
        [Server]
        private void CloseStorageUIs()
        {
            AttachedContainer[] containers = GetComponentsInChildren<AttachedContainer>();
            IReadOnlyList<ContainerViewer> viewers = SceneRegistry<ContainerViewer>.All;
            foreach (AttachedContainer container in containers)
            {
                if (!container.HasUi)
                {
                    continue;
                }

                foreach (ContainerViewer viewer in viewers)
                {
                    if (viewer != null && viewer.HasContainer(container))
                    {
                        viewer.CloseContainerUI(container);
                    }
                }
            }
        }

        private void OnOpenChanged(bool previous, bool next, bool asServer)
        {
            if (!asServer)
            {
                ApplyLid(true);
            }
        }

        private void OnLockChanged(int previous, int next, bool asServer)
        {
            if (!asServer)
            {
                ApplyLockVisual();
            }
        }

        private void ApplyLid(bool animate)
        {
            if (_lid == null)
            {
                return;
            }

            DOTween.Kill(_lid);
            Vector3 position = _open ? _lidOpenPosition : _lidClosedPosition;
            Quaternion rotation = _open ? Quaternion.Euler(_lidOpenEuler) : _lidClosedRotation;
            if (!animate)
            {
                _lid.localPosition = position;
                _lid.localRotation = rotation;
                return;
            }

            _lid.DOLocalMove(position, LidSeconds).SetEase(Ease.OutCubic);
            _lid.DOLocalRotateQuaternion(rotation, LidSeconds).SetEase(Ease.OutCubic);
        }

        /// <summary>Shows the latch or the keypad and the matching body and lid meshes.</summary>
        private void ApplyLockVisual()
        {
            bool locked = IsLocked;
            if (_latch != null)
            {
                _latch.SetActive(!locked);
            }

            if (_idLock != null)
            {
                _idLock.SetActive(locked);
            }

            if (_body != null && (locked ? _secureBodyMesh : _plainBodyMesh) is Mesh body)
            {
                _body.sharedMesh = body;
            }

            if (_lidMesh != null && (locked ? _secureLidMesh : _plainLidMesh) is Mesh lid)
            {
                _lidMesh.sharedMesh = lid;
            }
        }

        private sealed class PryInteraction : DelayedInteraction, IInteraction
        {
            private readonly SupplyCrate _crate;
            public PryInteraction(SupplyCrate crate)
            {
                _crate = crate;
                Delay = PrySeconds;
                CheckInterval = 0.1f;
            }

            public int Priority => 35;

            public override string GetName(InteractionEvent e) => "Pry open";

            public override string GetGenericName() => "SupplyCratePry";

            public override Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Open;

            public override bool CanInteract(InteractionEvent e) =>
                _crate != null && !_crate.IsOpen && !_crate.IsLocked
                && ConstructionTool.Is(e.Source as Item, ConstructionToolKind.Crowbar)
                && InteractionExtensions.RangeCheck(e);

            protected override void StartDelayed(InteractionEvent e, InteractionReference reference) => _crate.ServerOpen();

            public override void Cancel(InteractionEvent e, InteractionReference reference)
            {
            }
        }

        private sealed class UnlockInteraction : IInteraction
        {
            private readonly SupplyCrate _crate;
            public UnlockInteraction(SupplyCrate crate) => _crate = crate;

            public int Priority => 30;

            public string GetName(InteractionEvent e) => "Unlock";

            public string GetGenericName() => "SupplyCrateUnlock";

            public Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Get(SS3D.Data.Generated.InteractionIcons.Unlock);

            // The ID check needs the server's records, so it waits for Start.
            public bool CanInteract(InteractionEvent e) =>
                _crate != null && _crate.IsLocked && !_crate.IsOpen
                && e.Source.GetComponentInParent<HumanInventory>() != null
                && InteractionExtensions.RangeCheck(e);

            public bool Start(InteractionEvent e, InteractionReference reference)
            {
                if (CanInteract(e))
                {
                    _crate.ServerTryUnlock(e.Source.GetComponentInParent<HumanInventory>());
                }

                return false;
            }
        }

        private sealed class CloseInteraction : IInteraction
        {
            private readonly SupplyCrate _crate;
            public CloseInteraction(SupplyCrate crate) => _crate = crate;

            public int Priority => 20;

            public string GetName(InteractionEvent e) => "Close crate";

            public string GetGenericName() => "SupplyCrateClose";

            public Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Open;

            public bool CanInteract(InteractionEvent e) =>
                _crate != null && _crate.IsOpen && InteractionExtensions.RangeCheck(e);

            public bool Start(InteractionEvent e, InteractionReference reference)
            {
                if (CanInteract(e))
                {
                    _crate.ServerClose();
                }

                return false;
            }
        }
    }
}
