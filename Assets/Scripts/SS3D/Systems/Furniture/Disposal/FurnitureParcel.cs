using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Rendering.URP;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A crate's, locker's or gas canister's side of disposals (design disposal.md §4, /tg/ <c>obj/item/delivery/big</c>). A package wrapper
    /// seals it shut into a large parcel that is tagged and unwrapped like any; wrapped or not, a delivery chute takes it
    /// and the pipes carry it. The object stays itself under the paper, so what it holds and its lock come through as
    /// they were.
    /// </summary>
    public sealed class FurnitureParcel : InteractionTargetNetworkBehaviour, IObjectCover, IDisposalDelivery,
        IExamineContentProvider, IPersistentSetup, ISaleTagged
    {
        /// <summary>/tg/ <c>use(3)</c>.</summary>
        public const int Sheets = 3;

        /// <summary>The least it slides as it comes out, tiles, so it always settles and takes its new tile.</summary>
        private const float MinSlide = 0.25f;

        [SerializeField, Tooltip("The paper, shown while wrapped. Swap its mesh for this object's own parcel model.")]
        private GameObject _cover;

        [SerializeField, Tooltip("The label on the paper's side, shown once it is tagged.")]
        private GameObject _label;

        [SerializeField, Tooltip("What tearing the paper off by hand leaves on the floor.")]
        private NetworkObject _shreds;

        private readonly SyncVar<bool> _wrapped = new();
        private readonly SyncVar<byte> _destination = new();
        private readonly SyncVar<bool> _stowed = new();

        // The sales barcode (ISaleTagged): who is paid when it is exported.
        private readonly SyncVar<uint> _salePayee = new();
        private readonly SyncVar<string> _salePayeeName = new(string.Empty);
        private readonly SyncVar<float> _saleCut = new();

        // What this peer switched off, so only that comes back on.
        private readonly List<Renderer> _hidden = new();
        private readonly List<Collider> _disabled = new();

        public bool Wrapped => _wrapped.Value;

        /// <summary>It is in a chute or the pipes: unseen, and nothing touches it.</summary>
        public bool Stowed => _stowed.Value;

        public DisposalDestination Destination => (DisposalDestination)_destination.Value;

        /// <summary>Shut, which wrapping needs.</summary>
        public bool Closed => !TryGetComponent(out IStorageAccessGate gate) || !gate.AllowsStorageAccess;

        /// <summary>Fixed to the floor, which wrapping doesn't take (/tg/ <c>anchored</c>).</summary>
        public bool Bolted => TryGetComponent(out Draggable draggable) && draggable.IsLocked;

        bool IObjectCover.Covering => Wrapped;

        string IObjectCover.CoverName =>
            ExamineText.Get(DisposalExamineKeys.LargeParcel, DisposalExamineKeys.LargeParcelFallback);

        string IObjectCover.CoverDescription =>
            ExamineText.Get(DisposalExamineKeys.LargeParcelAbout, DisposalExamineKeys.LargeParcelAboutFallback);

        bool IObjectCover.Keeps(IInteractionTarget target) =>
            ReferenceEquals(target, this) || target is Draggable || target is PaperMounts;

        protected override void OnAwake()
        {
            base.OnAwake();
            _wrapped.OnChange += HandleLookChanged;
            _stowed.OnChange += HandleLookChanged;
            _destination.OnChange += (_, _, _) => ApplyLabel();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            Wrapped
                ? new IInteraction[] { new DisposalTagInteraction(this), new UnwrapInteraction(this) }
                : Array.Empty<IInteraction>();

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            // Wrapped, only the paper is examined, so its note is mentioned from here.
            if (Wrapped && TryGetComponent(out PaperMounts notes))
            {
                notes.AppendSections(examinable, sections);
            }

            if (Wrapped && Destination != DisposalDestination.None)
            {
                sections?.Add(new ExamineSection(
                    ExamineText.Get(DisposalExamineKeys.Tag, DisposalExamineKeys.TagFallback,
                        DisposalDestinations.NameOf(Destination)), ExamineBand.Close));
            }

            if (SalePayee != 0)
            {
                sections?.Add(new ExamineSection(
                    ExamineText.Get(DisposalExamineKeys.Barcode, DisposalExamineKeys.BarcodeFallback), ExamineBand.Close));
            }
        }

        string IPersistentSetup.SetupKey => "disposal.wrapping";

        string IPersistentSetup.CaptureSetup() =>
            Wrapped ? JsonUtility.ToJson(new WrappingSetup { destination = _destination.Value }) : null;

        void IPersistentSetup.RestoreSetup(string json)
        {
            bool wrapped = !string.IsNullOrEmpty(json);
            _destination.Value = wrapped ? (byte)JsonUtility.FromJson<WrappingSetup>(json).destination : (byte)0;
            _wrapped.Value = wrapped;
            ApplyLook();
        }

        public void ServerSetDestination(DisposalDestination destination)
        {
            _destination.Value = (byte)destination;
            ApplyLabel();
        }

        public uint SalePayee => _salePayee.Value;

        public string SalePayeeName => _salePayeeName.Value;

        public float SaleCut => _saleCut.Value;

        public bool CanTagForSale => Wrapped && _salePayee.Value == 0;

        public void ServerTagForSale(uint payee, string payeeName, float cut)
        {
            _salePayee.Value = payee;
            _salePayeeName.Value = payeeName;
            _saleCut.Value = cut;
        }

        /// <summary>Server: seals it. The caller has checked that it is shut and loose.</summary>
        public void ServerWrap()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _wrapped.Value = true;
            ApplyLook();
        }

        /// <summary>Server: into a chute: let go of, unseen and untouchable until <see cref="ServerLetOut"/>.</summary>
        public void ServerStow()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (TryGetComponent(out Draggable draggable))
            {
                if (draggable.Dragged)
                {
                    draggable.ServerSetDrag(false, null);
                }

                draggable.ServerStopSlide();
            }

            _stowed.Value = true;
            ApplyLook();
        }

        /// <summary>Server: carried along under the floor, at its own height.</summary>
        public void ServerCarry(Vector3 position) =>
            transform.position = new Vector3(position.x, transform.position.y, position.z);

        /// <summary>
        /// Server: out again on the tile nearest <paramref name="at"/>, sliding about <paramref name="tiles"/> on along
        /// <paramref name="way"/> until something stops it.
        /// </summary>
        public void ServerLetOut(Vector3 at, Vector3 way, float tiles)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            ServerCarry(new Vector3(Mathf.Round(at.x), 0f, Mathf.Round(at.z)));
            _stowed.Value = false;
            // Colliders first, where it now stands: the slide sweeps their box.
            ApplyLook();
            Physics.SyncTransforms();
            if (TryGetComponent(out Draggable draggable))
            {
                way.y = 0f;
                float speed = Mathf.Max(MinSlide, tiles) * ShoveRules.DecayRate;
                draggable.ServerPushSlide(way.normalized * speed, ShoveRules.DecayRate, speed);
            }
        }

        private void HandleLookChanged(bool previous, bool next, bool asServer) => ApplyLook();

        private void ApplyLabel()
        {
            if (_label != null)
            {
                _label.SetActive(Wrapped && Destination != DisposalDestination.None);
            }
        }

        /// <summary>Every peer: the paper over it, or nothing of it at all while stowed.</summary>
        private void ApplyLook()
        {
            foreach (Renderer part in _hidden)
            {
                RendererHiding.Set(part, RendererHiding.Reason.Wrapped, false);
                RendererHiding.Set(part, RendererHiding.Reason.Stowed, false);
            }

            foreach (Collider part in _disabled)
            {
                if (part != null)
                {
                    part.enabled = true;
                }
            }

            _hidden.Clear();
            _disabled.Clear();
            if (_cover != null)
            {
                _cover.SetActive(Wrapped);
            }

            ApplyLabel();

            if (!Wrapped && !Stowed)
            {
                return;
            }

            foreach (Renderer part in GetComponentsInChildren<Renderer>(true))
            {
                // What it holds is inside the paper anyway, and could leave it by another way (a broken locker).
                bool own = part.GetComponentInParent<Item>(true) == null;
                bool paper = _cover != null && part.transform.IsChildOf(_cover.transform);
                bool wrapped = Wrapped && own && !paper;
                if (!wrapped && !Stowed)
                {
                    continue;
                }

                RendererHiding.Set(part, RendererHiding.Reason.Wrapped, wrapped);
                RendererHiding.Set(part, RendererHiding.Reason.Stowed, Stowed);
                _hidden.Add(part);
            }

            if (!Stowed)
            {
                return;
            }

            foreach (Collider part in GetComponentsInChildren<Collider>(true))
            {
                if (part.enabled)
                {
                    part.enabled = false;
                    _disabled.Add(part);
                }
            }
        }

        /// <summary>
        /// Server: the paper comes off: torn by hand, leaving shreds where the thing stands, or <paramref name="cut"/> by a
        /// box cutter, leaving none.
        /// </summary>
        internal void ServerUnwrap(NetworkObject actor, bool cut = false)
        {
            if (!IsServerInitialized || !Wrapped)
            {
                return;
            }

            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.DisposalUnwrapped, actor, actor, null, ActionVisibility.Public);
            }

            DisposalEffects.Play(cut ? DisposalAudioTrackIds.BoxCut : DisposalAudioTrackIds.UnwrapRip, transform.position);
            // At the feet of whoever does it (/tg/ post_unwrap_contents), so the shreds aren't under the thing.
            Vector3 at = actor != null ? actor.transform.position : transform.position;
            if (!cut)
            {
                DisposalEffects.LeaveShreds(_shreds, at);
            }

            Item note = TryGetComponent(out PaperMounts notes) ? notes.ServerRemoveParcelNote() : null;
            if (note != null)
            {
                ItemLifecycle.ServerReleaseToWorld(note, at, Quaternion.identity, onSurface: true);
            }

            SubSystems.GetOrNull<NameLabelSubSystem>()?.ServerSet(NetworkObject, null, onCover: true); // it was on the paper
            _wrapped.Value = false;
            _destination.Value = 0;
            ServerTagForSale(0, string.Empty, 0f);
            ApplyLook();
        }

        /// <summary>A large parcel is torn open with an empty hand (/tg/ <c>delivery/big/attack_hand</c>).</summary>
        private sealed class UnwrapInteraction : DelayedInteraction, IInteraction
        {
            private const float Seconds = 1.5f;

            private readonly FurnitureParcel _parcel;

            public UnwrapInteraction(FurnitureParcel parcel)
            {
                _parcel = parcel;
                Delay = Seconds;
            }

            public int Priority => 30;

            public override string GetName(InteractionEvent interactionEvent) => "Unwrap";

            public override Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _parcel != null && _parcel.Wrapped && HeldItems.GetHeldItem(interactionEvent) == null
                && InteractionExtensions.RangeCheck(interactionEvent);

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (_parcel != null && CanInteract(interactionEvent))
                {
                    _parcel.ServerUnwrap(DisposalActor.Of(interactionEvent));
                }
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
                ReleaseCancelHooks();
            }
        }

        [Serializable]
        private sealed class WrappingSetup
        {
            public int destination;
        }
    }
}
