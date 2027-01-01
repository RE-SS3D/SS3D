using System.Collections.Generic;
using Coimbra;
using DG.Tweening;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Construction;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using SS3D.Systems.Rounds;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The crate an approved order arrives in (cargo.md §5): furniture, solid to walk into and never picked up,
    /// dragged where it is wanted, that holds the pack's contents in its storage. Its pack picks its style (one of Eiko's
    /// crate models) and whether it ships ID-locked. It starts closed, and its storage is shut while it is:
    /// <list type="bullet">
    /// <item>an ordinary crate's lid comes off by hand;</item>
    /// <item>a wooden crate is nailed shut and pried open with a crowbar;</item>
    /// <item>a secure crate (the lock topper, red light lit) unlocks for the orderer's ID or an ID with the pack's
    /// lock access, and then opens by hand. The same ID locks it again.</item>
    /// </list>
    /// Examine names its style, then what it contains, how it opens and who ordered it. While it is open, a few of the items
    /// show inside (<see cref="SupplyCrateContentsPreview"/>).
    /// </summary>
    /// <remarks>
    /// Storage rides on the <see cref="IStorageAccessGate"/> the way a locker's does: the container's own Store and
    /// View interactions come from its <c>ContainerInteractive</c> and hide themselves while the gate is shut. The
    /// look, lid animation, lights and contents preview are client presentation, driven by SyncVars. Built by
    /// <c>SupplyCrateSetup</c>, as a small and a large prefab.
    /// </remarks>
    public sealed class SupplyCrate : InteractionTargetNetworkBehaviour, IStorageAccessGate, IExamineContentProvider, IExamineDescriptionProvider, IUseTarget
    {
        /// <summary>Seconds a crowbar takes to pry a wooden crate's lid off.</summary>
        public const float PrySeconds = 1.5f;

        /// <summary>Contents that do not fit the crate's grid are set down this far to its side.</summary>
        private const float OverflowDistance = 0.9f;

        [SerializeField]
        [Tooltip("The crate's storage. Found among the children when empty.")]
        private AttachedContainer _storage;

        [SerializeField]
        [Tooltip("The sheet the packing slip is printed on (the Paper item).")]
        private ObjectAssetReference _packingSlip;

        [SerializeField]
        [Tooltip("Where the packing slip is taped, outside the crate (a child of Body, kept on the body's front face).")]
        private PaperMount _slipMount;

        [SerializeField]
        [Tooltip("Keeps a department's free crate shut until it is where it was going.")]
        private CrateDeliveryLock _delivery;

        [SerializeField]
        [Tooltip("Draws the crate body, on a child pivoted at its base so it can squash and stretch. The lid and the "
            + "contents preview ride on it.")]
        private MeshFilter _body;

        [SerializeField]
        [Tooltip("The lid's pivot, at its base centre: it stretches and squashes from there.")]
        private Transform _lid;

        [SerializeField]
        private MeshFilter _lidMesh;

        [SerializeField]
        private MeshRenderer _lidRenderer;

        [SerializeField]
        [Tooltip("The packing chips inside the crate (Eiko's model), on the body; shown while it is open and holds something.")]
        private MeshFilter _packing;

        [SerializeField]
        [Tooltip("Every style's meshes for this crate's size.")]
        private SupplyCrateLook[] _looks = System.Array.Empty<SupplyCrateLook>();

        [SerializeField]
        private Material _palette;

        [SerializeField]
        private Material _greenLit;

        [SerializeField]
        private Material _greenDark;

        [SerializeField]
        private Material _redLit;

        [SerializeField]
        private Material _redDark;

        private readonly SyncVar<bool> _open = new();

        private readonly SyncVar<int> _style = new();

        private readonly SyncVar<bool> _secure = new();

        private readonly SyncVar<bool> _locked = new();

        // AccessLevel's bits; 0 is no department. An int because every level fits and SyncVar needs no enum writer.
        private readonly SyncVar<int> _lockAccess = new();

        // CrewRecordId.Value of the ID that opens it: the orderer's, or that of whom it is for; 0 when it is nobody's.
        private readonly SyncVar<uint> _ownerRecord = new();

        private readonly SyncVar<string> _orderedBy = new(string.Empty);

        private readonly SyncVar<string> _recipient = new(string.Empty);

        private readonly SyncVar<bool> _isPrivate = new();

        private readonly SyncVar<string> _opensFor = new(string.Empty);

        private readonly SyncVar<int> _orderId = new();

        private readonly SyncVar<string> _packName = new(string.Empty);

        private readonly SyncVar<string> _manifest = new(string.Empty);

        private Vector3 _lidBase;
        private Vector2Int _lights = new(-1, -1);
        private Transform _preview;
        private int _previewCount = -1;
        private IInteraction[] _interactions;

        public bool IsOpen => _open.Value;

        public SupplyCrateStyle Style => (SupplyCrateStyle)_style.Value;

        /// <summary>True for a crate with the ID lock topper, locked or not.</summary>
        public bool IsSecure => _secure.Value;

        /// <summary>True while a secure crate's lock holds its lid shut.</summary>
        public bool IsLocked => _secure.Value && _locked.Value;

        /// <summary>A wooden crate: pried open with a crowbar rather than opened by hand.</summary>
        public bool NeedsCrowbar => SupplyCrateStyles.NeedsCrowbar(Style);

        public AccessLevel LockAccess => (AccessLevel)(ulong)_lockAccess.Value;

        public CrewRecordId OrdererRecord => new(_ownerRecord.Value);

        public string OrderedBy => _orderedBy.Value;

        /// <summary>Who Cargo ordered it for; empty when that is <see cref="OrderedBy"/>.</summary>
        public string Recipient => _recipient.Value;

        public int OrderId => _orderId.Value;

        public string PackName => _packName.Value;

        /// <summary>The printed manifest ("2× Medkit, 1× Health Scanner"); empty until the crate is packed.</summary>
        public string Manifest => _manifest.Value;

        /// <summary>How many items the open crate shows inside it (client presentation).</summary>
        public int PreviewCount => SupplyCrateContentsPreview.ItemCount(_preview);

        /// <summary>True while the packing chips show inside the open crate (only while it holds something).</summary>
        public bool PackingShown => _packing != null && _packing.gameObject.activeSelf;

        /// <summary>True when the lid is drawn: closed, or still mid-animation.</summary>
        public bool LidShown => _lid != null && _lid.gameObject.activeSelf;

        /// <summary>The lid mesh drawn now: the style's lid, or its secure lid.</summary>
        public Mesh LidMesh => _lidMesh != null ? _lidMesh.sharedMesh : null;

        /// <summary>The lid's materials as drawn now, lock lights included.</summary>
        public Material[] LidMaterials => _lidRenderer != null ? _lidRenderer.sharedMaterials : System.Array.Empty<Material>();

        /// <inheritdoc />
        public bool AllowsStorageAccess => _open.Value;

        protected override void OnAwake()
        {
            base.OnAwake();
            _open.OnChange += OnOpenChanged;
            _style.OnChange += OnLookChanged;
            _secure.OnChange += OnSecureChanged;
            _locked.OnChange += OnLockedChanged;
            if (_storage == null)
            {
                _storage = GetComponentInChildren<AttachedContainer>(true);
            }

            _lidBase = _lid != null ? _lid.localPosition : Vector3.zero;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyLook();
            ApplyLid(false);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            ClearPreview();
        }

        /// <summary>
        /// Server: packs the crate for <paramref name="pack"/>: its style and lock, its manifest and label, and its contents
        /// in the storage. What the grid cannot take is set down beside the crate rather than lost. One a department gets free
        /// stays shut until it is there, and its slip is never wrong.
        /// </summary>
        public void ServerPack(SupplyPack pack, CrateShipment shipment)
        {
            if (this.RefuseOnClient()) return;
            if (pack == null)
            {
                return;
            }

            int orderId = shipment.OrderId;
            Department department = shipment.Department;
            _orderId.Value = orderId;
            _packName.Value = pack.Name ?? string.Empty;
            _manifest.Value = SupplyManifest.Describe(pack);
            _orderedBy.Value = shipment.OrderedBy.Trim();
            _opensFor.Value = shipment.OpenerName;
            _recipient.Value = shipment.Recipient;
            _isPrivate.Value = shipment.IsPrivate;
            _ownerRecord.Value = shipment.Opener.Value;
            _lockAccess.Value = (int)(ulong)shipment.LockAccess(pack);
            _style.Value = (int)pack.CrateStyle;
            _secure.Value = shipment.IsSecure(pack);
            _locked.Value = _secure.Value;
            _open.Value = false;
            _delivery.ServerSet(department, orderId);

            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                Debug.LogWarning($"Supply crate for order #{orderId}: no item subsystem to pack it with", this);
                return;
            }

            // Now and then the paperwork is wrong (PackingSlipAudit): an item never packed, or the wrong pack or name.
            ManifestError error = department == Department.None ? RollManifestError(pack) : ManifestError.None;
            int skipped = error == ManifestError.MissingItem ? UnityEngine.Random.Range(0, pack.Contents.Count) : -1;
            int index = -1;
            int overflow = 0;
            foreach (ObjectAssetReference reference in pack.Contents)
            {
                index++;
                if (reference == null || string.IsNullOrEmpty(reference.Id) || index == skipped)
                {
                    continue;
                }

                if (SupplyCrateSpawner.ServerStandBeside(reference, transform.position))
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

            if (pack.Creature.Length > 0 && !SupplyCrateSpawner.ServerSpawnBeside(pack.Creature, this))
            {
                Debug.LogWarning($"Supply crate for order #{orderId} ({pack.Name}): no {pack.Creature} came with it", this);
            }

            PackSlip(items, pack, shipment, error);
        }

        /// <summary>Server: whether this crate's slip is wrong, and how. A mistake only it can make: a missing item needs contents, a wrong name needs an orderer.</summary>
        private ManifestError RollManifestError(SupplyPack pack)
        {
            if (UnityEngine.Random.value >= PackingSlipAudit.ErrorChance)
            {
                return ManifestError.None;
            }

            List<ManifestError> possible = new() { ManifestError.WrongPack };
            if (pack.Contents.Count > 0)
            {
                possible.Add(ManifestError.MissingItem);
            }

            if (!string.IsNullOrEmpty(_orderedBy.Value))
            {
                possible.Add(ManifestError.WrongOrderer);
            }

            return possible[UnityEngine.Random.Range(0, possible.Count)];
        }

        private static string Decoy(string[] decoys, string real)
        {
            string decoy = decoys[UnityEngine.Random.Range(0, decoys.Length)];
            return decoy == real ? decoys[(System.Array.IndexOf(decoys, decoy) + 1) % decoys.Length] : decoy;
        }

        /// <summary>
        /// Server: a packing slip taped to the outside of the crate, printed with the order, the crate and what's in it (or, now
        /// and then, with a mistake). Stamped and handed back at the cargo console, it's graded (<see cref="PackingSlipReceipts"/>).
        /// </summary>
        private void PackSlip(ItemSubSystem items, SupplyPack pack, CrateShipment shipment, ManifestError error)
        {
            if (_packingSlip == null || string.IsNullOrEmpty(_packingSlip.Id))
            {
                return;
            }

            // Taped outside, so the slip can be torn off a crate that's closed or locked (PaperMounts).
            AttachedContainer holder = _slipMount != null ? _slipMount.Container : _storage;
            Item slip = holder != null ? items.SpawnItemInContainer(_packingSlip.Id, holder) : null;
            if (slip == null)
            {
                Vector3 beside = transform.position - (transform.right * OverflowDistance) + (Vector3.up * 0.1f);
                slip = items.SpawnItemAtRest(_packingSlip.Id, beside, transform.eulerAngles.y);
            }

            if (slip == null || !slip.TryGetComponent(out NetworkedCanvas canvas))
            {
                return;
            }

            PackingSlipData data = new()
            {
                OrderId = shipment.OrderId,
                PackName = error == ManifestError.WrongPack ? Decoy(PackingSlipAudit.DecoyPacks, pack.Name) : pack.Name,
                Cost = shipment.Price > 0 ? shipment.Price : pack.Cost,
                OrderedBy = error == ManifestError.WrongOrderer ? Decoy(PackingSlipAudit.DecoyNames, _orderedBy.Value) : _orderedBy.Value,
                Recipient = shipment.Recipient,
                Reason = shipment.Reason,
                PaidBy = shipment.ChargedTo != Department.None ? DepartmentDisplay.GetName(shipment.ChargedTo) : string.Empty,
                ApprovedBy = shipment.ApprovedBy,
                Crate = SupplyManifest.Readable(pack.CrateStyle.ToString()),
                Secure = shipment.IsSecure(pack),
                ShippedAtSeconds = SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0,
                Lines = SupplyManifest.Count(pack),
            };
            canvas.ServerPrint(0, PackingSlip.Build(data, PaperSettings.Get().PrintFont));
            // A quick stamp (a click with a stamp) lands in the slip's box.
            canvas.ServerSetStampArea(PackingSlip.StampBox);
            PackingSlipReceipts.Register(canvas, new PackingSlipRecord
            {
                OrderId = shipment.OrderId,
                Cost = pack.Cost,
                SignedForBy = shipment.SignedForBy,
                Error = error,
            });
        }

        /// <summary>
        /// Server: takes the lid off for <paramref name="user"/>, who hears of it when it isn't where it was going yet. False
        /// when it is already open or a lock holds it.
        /// </summary>
        public bool ServerOpen(HumanInventory user = null)
        {
            if (this.RefuseOnClient()) return false;
            if (_open.Value || IsLocked || !_delivery.ServerMayOpen(user))
            {
                return false;
            }

            _open.Value = true;
            _delivery.ServerOpened();
            return true;
        }

        /// <summary>Server: releases a secure crate's lock for <paramref name="inventory"/>'s ID. False without the right ID.</summary>
        public bool ServerTryUnlock(HumanInventory inventory)
        {
            if (this.RefuseOnClient()) return false;
            return ServerTrySetLocked(inventory, false);
        }

        /// <summary>Server: locks a closed secure crate again for the right ID.</summary>
        public bool ServerTryLock(HumanInventory inventory)
        {
            if (this.RefuseOnClient()) return false;
            return ServerTrySetLocked(inventory, true);
        }

        /// <summary>Server: an admin's lock or unlock, without an ID. False on an open or unsecured crate.</summary>
        public bool ServerAdminSetLocked(bool locked)
        {
            if (this.RefuseOnClient()) return false;
            return ServerTrySetLocked(null, locked, needsId: false);
        }

        /// <summary>Server: puts the lid back on, closing any storage panel showing the crate. The lock stays as it was.</summary>
        public bool ServerClose()
        {
            if (this.RefuseOnClient()) return false;
            if (!_open.Value)
            {
                return false;
            }

            _open.Value = false;
            CloseStorageUIs();
            return true;
        }

        /// <summary>
        /// Server: whether <paramref name="inventory"/> carries an ID this crate's lock answers to: the orderer's
        /// (tgstation's account-locked crates), or one with the pack's lock access (its secure crates). A crate with
        /// neither, such as one placed from the map editor, answers to any ID.
        /// </summary>
        public bool ServerAcceptsId(HumanInventory inventory)
        {
            if (this.RefuseOnClient()) return false;
            if (inventory == null)
            {
                return false;
            }

            bool hasId = AccessCredentialResolver.TryResolveBoundRecord(inventory, out CrewRecordId record, out _);
            if (hasId && _ownerRecord.Value != CrewRecordId.None && record.Value == _ownerRecord.Value)
            {
                return true;
            }

            if (_lockAccess.Value != 0)
            {
                return SubSystems.TryGet(out IdAccessSubSystem idAccess)
                    && idAccess.CheckAccess(inventory, new AccessMask(LockAccess), GetComponent<IAuthLogDevice>()).Passed;
            }

            return hasId && _ownerRecord.Value == CrewRecordId.None;
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new OpenInteraction(this), new PryInteraction(this), new UnlockInteraction(this),
                new LockInteraction(this), new CloseInteraction(this),
            };

        /// <summary>"A medical crate. Too heavy to pick up.": the description names the crate's style.</summary>
        public string Describe(string staticDescription)
        {
            int style = Mathf.Clamp(_style.Value, 0, ExamineCargoKeys.Styles.Length - 1);
            (string key, string english) = ExamineCargoKeys.Styles[style];
            return ExamineText.Get(ExamineCargoKeys.Description, ExamineCargoKeys.DescriptionFallback, ExamineText.Get(key, english));
        }

        /// <summary>What it contains, how it opens, and who ordered it.</summary>
        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            // The label: what was ordered and by whom. The contents are on the packing slip inside, and can change.
            if (!string.IsNullOrEmpty(_packName.Value))
            {
                sections.Add(new ExamineSection(LabelText()));
            }

            if (_open.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.Open, ExamineCargoKeys.OpenFallback)));
            }
            else if (NeedsCrowbar)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.Sealed, ExamineCargoKeys.SealedFallback)));
            }
            else if (IsLocked)
            {
                sections.Add(LockedSection());
            }
            else if (_secure.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.Unlocked, ExamineCargoKeys.UnlockedFallback)));
            }
            else
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.Closed, ExamineCargoKeys.ClosedFallback)));
            }

        }

        private string LabelText()
        {
            if (!string.IsNullOrEmpty(_recipient.Value))
            {
                return string.IsNullOrEmpty(_orderedBy.Value)
                    ? ExamineText.Get(ExamineCargoKeys.PackRecipient, ExamineCargoKeys.PackRecipientFallback, _packName.Value, _recipient.Value)
                    : ExamineText.Get(ExamineCargoKeys.PackRecipientOrderer, ExamineCargoKeys.PackRecipientOrdererFallback, _packName.Value,
                        _recipient.Value, _orderedBy.Value);
            }

            if (string.IsNullOrEmpty(_orderedBy.Value))
            {
                return ExamineText.Get(ExamineCargoKeys.Pack, ExamineCargoKeys.PackFallback, _packName.Value);
            }

            return _isPrivate.Value
                ? ExamineText.Get(ExamineCargoKeys.PackBuyer, ExamineCargoKeys.PackBuyerFallback, _packName.Value, _orderedBy.Value)
                : ExamineText.Get(ExamineCargoKeys.PackOrderer, ExamineCargoKeys.PackOrdererFallback, _packName.Value, _orderedBy.Value);
        }

        private ExamineSection LockedSection()
        {
            string opener = _opensFor.Value;
            bool owner = _ownerRecord.Value != CrewRecordId.None && !string.IsNullOrEmpty(opener);
            bool access = _lockAccess.Value != 0;
            if (owner && access)
            {
                return new ExamineSection(ExamineText.Get(ExamineCargoKeys.LockedBoth, ExamineCargoKeys.LockedBothFallback, opener, LockAccess));
            }

            if (owner)
            {
                return new ExamineSection(ExamineText.Get(ExamineCargoKeys.LockedOrderer, ExamineCargoKeys.LockedOrdererFallback, opener));
            }

            return access
                ? new ExamineSection(ExamineText.Get(ExamineCargoKeys.Locked, ExamineCargoKeys.LockedFallback, LockAccess))
                : new ExamineSection(ExamineText.Get(ExamineCargoKeys.LockedAnyId, ExamineCargoKeys.LockedAnyIdFallback));
        }

        private bool ServerTrySetLocked(HumanInventory inventory, bool locked, bool needsId = true)
        {
            if (this.RefuseOnClient()) return false;
            if (!_secure.Value || _open.Value || _locked.Value == locked || (needsId && !ServerAcceptsId(inventory)))
            {
                return false;
            }

            _locked.Value = locked;
            return true;
        }

        /// <summary>
        /// Server: closes the storage panel of every <see cref="ContainerViewer"/> still showing this crate's
        /// containers, so no panel outlives the lid (as <c>Locker.CloseStorageUIs</c>).
        /// </summary>
        private void CloseStorageUIs()
        {
            if (this.RefuseOnClient()) return;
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

        // The look and lights are idempotent, so they apply on either side: a host shows them at once instead of a
        // tick later, when its client side catches up.
        private void OnLookChanged(int previous, int next, bool asServer) => ApplyLook();

        private void OnSecureChanged(bool previous, bool next, bool asServer) => ApplyLook();

        private void OnLockedChanged(bool previous, bool next, bool asServer) => ApplyLights();

        // On a slow client the items can reach the storage after the lid comes off, and anyone can take them out while
        // it is open: keep the preview in step with the count.
        private void LateUpdate()
        {
            if (_open.Value && _storage != null && _previewCount != _storage.ItemCount && IsClientInitialized)
            {
                RefreshPreview();
            }
        }

        /// <summary>Draws the body and lid of this crate's style, with the lock topper when it is secure.</summary>
        private void ApplyLook()
        {
            SupplyCrateLook look = FindLook(Style) ?? FindLook(SupplyCrateStyle.Plain);
            if (look == null)
            {
                return;
            }

            if (_body != null && look.Body != null)
            {
                _body.sharedMesh = look.Body;
                if (_slipMount != null)
                {
                    // Taped to the middle of the front face, whatever the style's size.
                    Bounds front = look.Body.bounds;
                    _slipMount.transform.localPosition = new Vector3(front.center.x, front.center.y, front.max.z + 0.002f);
                    _slipMount.transform.localRotation = Quaternion.identity;
                }
            }

            bool secureLid = _secure.Value && look.SecureLid != null;
            Mesh lid = secureLid ? look.SecureLid : look.Lid;
            _lights = secureLid ? look.SecureLidLights : look.LidLights;
            _lidBase = look.LidBase;
            if (_lidMesh != null && lid != null)
            {
                _lidMesh.sharedMesh = lid;
            }

            if (_lid != null && !DOTween.IsTweening(_lid))
            {
                _lid.localPosition = _lidBase;
            }

            ApplyLights();
        }

        /// <summary>Red lit while locked, green lit once unlocked: the topper's two lights.</summary>
        private void ApplyLights()
        {
            if (_lidRenderer == null || _lidMesh == null || _lidMesh.sharedMesh == null)
            {
                return;
            }

            Material[] materials = new Material[_lidMesh.sharedMesh.subMeshCount];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = _palette;
            }

            bool locked = IsLocked;
            if (_lights.x >= 0 && _lights.x < materials.Length)
            {
                materials[_lights.x] = locked ? _greenDark : _greenLit;
            }

            if (_lights.y >= 0 && _lights.y < materials.Length)
            {
                materials[_lights.y] = locked ? _redLit : _redDark;
            }

            _lidRenderer.sharedMaterials = materials;
        }

        private SupplyCrateLook FindLook(SupplyCrateStyle style)
        {
            foreach (SupplyCrateLook look in _looks)
            {
                if (look != null && look.Style == style)
                {
                    return look;
                }
            }

            return null;
        }

        /// <summary>
        /// Opening: the lid braces, stretches up as it is pulled, pops free and vanishes, and the crate squashes,
        /// stretches after it and springs back. Closing: the lid drops back on and both squash before settling.
        /// </summary>
        private void ApplyLid(bool animate)
        {
            if (_lid == null)
            {
                RefreshPreview();
                return;
            }

            _lid.DOKill();
            Transform body = _body != null ? _body.transform : null;
            if (body != null)
            {
                body.DOKill();
                body.localScale = Vector3.one;
            }

            if (!animate)
            {
                _lid.localPosition = _lidBase;
                _lid.localScale = Vector3.one;
                _lid.gameObject.SetActive(!_open.Value);
                RefreshPreview();
                return;
            }

            _lid.gameObject.SetActive(true);
            Sequence sequence = DOTween.Sequence().SetTarget(_lid).SetLink(gameObject);
            Sequence crate = body != null ? DOTween.Sequence().SetTarget(body).SetLink(gameObject) : null;
            if (_open.Value)
            {
                _lid.localPosition = _lidBase;
                _lid.localScale = Vector3.one;
                RefreshPreview();
                sequence.Append(_lid.DOScale(new Vector3(1.06f, 0.8f, 1.06f), 0.07f).SetEase(Ease.OutQuad));
                sequence.Append(_lid.DOScale(new Vector3(0.86f, 1.6f, 0.86f), 0.13f).SetEase(Ease.OutQuad));
                sequence.Append(_lid.DOLocalMoveY(_lidBase.y + 0.3f, 0.16f).SetEase(Ease.OutQuad));
                sequence.Join(_lid.DOScale(Vector3.zero, 0.16f).SetEase(Ease.InBack));
                crate?.Append(body.DOScale(new Vector3(1.05f, 0.92f, 1.05f), 0.07f).SetEase(Ease.OutQuad));
                crate?.Append(body.DOScale(new Vector3(0.96f, 1.07f, 0.96f), 0.13f).SetEase(Ease.OutQuad));
                crate?.Append(body.DOScale(Vector3.one, 0.4f).SetEase(Ease.OutElastic));
                sequence.OnComplete(() =>
                {
                    _lid.gameObject.SetActive(false);
                    _lid.localPosition = _lidBase;
                    _lid.localScale = Vector3.one;
                });
                return;
            }

            _lid.localPosition = _lidBase + (Vector3.up * 0.45f);
            _lid.localScale = new Vector3(0.9f, 1.2f, 0.9f);
            sequence.Append(_lid.DOLocalMoveY(_lidBase.y, 0.16f).SetEase(Ease.InQuad));
            sequence.Join(_lid.DOScale(new Vector3(0.95f, 1.1f, 0.95f), 0.16f));
            sequence.AppendCallback(RefreshPreview);
            sequence.Append(_lid.DOScale(new Vector3(1.2f, 0.6f, 1.2f), 0.06f).SetEase(Ease.OutQuad));
            sequence.Append(_lid.DOScale(Vector3.one, 0.3f).SetEase(Ease.OutElastic));
            crate?.AppendInterval(0.16f);
            crate?.Append(body.DOScale(new Vector3(1.1f, 0.85f, 1.1f), 0.06f).SetEase(Ease.OutQuad));
            crate?.Append(body.DOScale(Vector3.one, 0.4f).SetEase(Ease.OutElastic));
        }

        /// <summary>
        /// Shows the packing chips inside an open crate and a few of its items nestled in them
        /// (<see cref="SupplyCrateContentsPreview"/>).
        /// </summary>
        private void RefreshPreview()
        {
            ClearPreview();
            if (_packing != null)
            {
                // An empty crate has nothing packed in it.
                _packing.gameObject.SetActive(_open.Value && _storage != null && SupplyCrateContentsPreview.GoodsCount(_storage) > 0);
            }

            if (!_open.Value || _storage == null)
            {
                return;
            }

            _previewCount = _storage.ItemCount;
            if (_body != null && _body.sharedMesh != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                // Sunk a little into the chips, so the items look packed rather than set on top.
                Bounds body = _body.sharedMesh.bounds;
                float floor = _packing != null && _packing.sharedMesh != null
                    ? _packing.sharedMesh.bounds.max.y - 0.03f
                    : body.min.y + 0.09f;
                _preview = SupplyCrateContentsPreview.Build(_body.transform, body, floor, _storage);
            }
        }

        private void ClearPreview()
        {
            _previewCount = -1;
            if (_preview == null)
            {
                return;
            }

            _preview.gameObject.Dispose(true);
            _preview = null;
        }

        private sealed class OpenInteraction : IUseInteraction
        {
            private readonly SupplyCrate _crate;
            public OpenInteraction(SupplyCrate crate) => _crate = crate;

            public int Priority => 35;

            public string GetName(InteractionEvent e) => "Open crate";

            public Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Open;

            public bool CanInteract(InteractionEvent e) =>
                _crate != null && !_crate.IsOpen && !_crate.IsLocked && !_crate.NeedsCrowbar
                && InteractionExtensions.RangeCheck(e);

            public bool Start(InteractionEvent e, InteractionReference reference)
            {
                if (CanInteract(e))
                {
                    _crate.ServerOpen(e.Source.GetComponentInParent<HumanInventory>());
                }

                return false;
            }
        }

        private sealed class PryInteraction : DelayedInteraction, IInteraction, IToolInteraction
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

            public override Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Open;

            public override bool CanInteract(InteractionEvent e) =>
                _crate != null && !_crate.IsOpen && _crate.NeedsCrowbar
                && ConstructionTool.Is(e.Source as Item, ConstructionToolKind.Crowbar)
                && InteractionExtensions.RangeCheck(e);

            protected override void StartDelayed(InteractionEvent e, InteractionReference reference)
            {
                if (_crate.ServerOpen(e.Source.GetComponentInParent<HumanInventory>()))
                {
                    ConstructionToolAudio.ServerPlayCrowbar(_crate.transform.position);
                }
            }

            public override void Cancel(InteractionEvent e, InteractionReference reference)
            {
            }
        }

        private sealed class UnlockInteraction : IUseInteraction
        {
            private readonly SupplyCrate _crate;
            public UnlockInteraction(SupplyCrate crate) => _crate = crate;

            public int Priority => 40;

            public string GetName(InteractionEvent e) => "Unlock";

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

        private sealed class LockInteraction : IUseInteraction
        {
            private readonly SupplyCrate _crate;
            public LockInteraction(SupplyCrate crate) => _crate = crate;

            public int Priority => 15;

            public string GetName(InteractionEvent e) => "Lock";

            public Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Get(SS3D.Data.Generated.InteractionIcons.Lock);

            public bool CanInteract(InteractionEvent e) =>
                _crate != null && _crate.IsSecure && !_crate.IsLocked && !_crate.IsOpen
                && e.Source.GetComponentInParent<HumanInventory>() != null
                && InteractionExtensions.RangeCheck(e);

            public bool Start(InteractionEvent e, InteractionReference reference)
            {
                if (CanInteract(e))
                {
                    _crate.ServerTryLock(e.Source.GetComponentInParent<HumanInventory>());
                }

                return false;
            }
        }

        private sealed class CloseInteraction : IUseInteraction
        {
            private readonly SupplyCrate _crate;
            public CloseInteraction(SupplyCrate crate) => _crate = crate;

            public int Priority => 20;

            public string GetName(InteractionEvent e) => "Close crate";

            public Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Get(SS3D.Data.Generated.InteractionIcons.Close);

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
