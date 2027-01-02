using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A wrapped parcel (design disposal.md §4, /tg/ <c>obj/item/delivery</c>): one item sealed in paper, carrying the
    /// destination a destination tagger stuck on it. Sort junctions read that, and nothing else. It is drawn to the size of
    /// what is in it (<see cref="ParcelShape"/>).
    /// </summary>
    public sealed class Parcel : NetworkActor, IInteractionTarget, IExamineContentProvider, IPersistentSetup, IDisposalDelivery, ISaleTagged
    {
        [SerializeField] private AttachedContainer _contents;

        [SerializeField, Tooltip("On top, holding the note's mount; rescaled so the sheet keeps its own shape.")]
        private Transform _noteAnchor;

        [SerializeField, Tooltip("The label on its side, shown once it is tagged.")]
        private GameObject _label;

        [SerializeField, Tooltip("What tearing its paper off by hand leaves on the floor.")]
        private NetworkObject _shreds;

        private readonly SyncVar<byte> _destination = new();

        // The sales barcode (ISaleTagged): who is paid when it is exported.
        private readonly SyncVar<uint> _salePayee = new();
        private readonly SyncVar<string> _salePayeeName = new(string.Empty);
        private readonly SyncVar<float> _saleCut = new();

        /// <summary>The scale its contents give it; zero until the server has measured them.</summary>
        private readonly SyncVar<Vector3> _shape = new();

        /// <summary>Where the prefab has it held, for one carried against the chest; null for the rest, held as they are.</summary>
        private Vector3? _frontGrip;

        public AttachedContainer Contents => _contents;

        /// <summary><see cref="DisposalDestination.None"/> until tagged.</summary>
        public DisposalDestination Destination => (DisposalDestination)_destination.Value;

        public void ServerSetDestination(DisposalDestination destination)
        {
            _destination.Value = (byte)destination;
            ApplyLabel();
        }

        public uint SalePayee => _salePayee.Value;

        public string SalePayeeName => _salePayeeName.Value;

        public float SaleCut => _saleCut.Value;

        public bool CanTagForSale => _salePayee.Value == 0;

        public void ServerTagForSale(uint payee, string payeeName, float cut)
        {
            _salePayee.Value = payee;
            _salePayeeName.Value = payeeName;
            _saleCut.Value = cut;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            if (TryGetComponent(out Item item) && item.AttachmentPoint != null && HoldAnimation.TakesBothArms(HoldStyles.Resolve(item)))
            {
                _frontGrip = item.AttachmentPoint.localPosition;
            }

            _shape.OnChange += (_, _, _) => ApplyShape();
            _destination.OnChange += (_, _, _) => ApplyLabel();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _contents.OnContentsChanged += HandleContentsChanged;
            ServerFit();
        }

        public override void OnStopServer()
        {
            _contents.OnContentsChanged -= HandleContentsChanged;
            base.OnStopServer();
        }

        private void HandleContentsChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type) =>
            ServerFit();

        /// <summary>Server: takes the size of what is in it. Emptied on its way to being deleted, it keeps the last one.</summary>
        private void ServerFit()
        {
            if (!IsServerInitialized || !TryGetComponent(out MeshFilter paper))
            {
                return;
            }

            Vector3 room = Vector3.zero;
            foreach (Item item in _contents.Items)
            {
                if (item != null && ParcelShape.TryMeasure(item.transform, out Vector3 size))
                {
                    room = Vector3.Max(room, ParcelShape.Sorted(size));
                }
            }

            if (room != Vector3.zero)
            {
                _shape.Value = ParcelShape.ScaleFor(room, paper.sharedMesh.bounds.size);
                ApplyShape();
            }
        }

        private void ApplyLabel()
        {
            if (_label != null)
            {
                _label.SetActive(Destination != DisposalDestination.None);
            }
        }

        private void ApplyShape()
        {
            Vector3 shape = _shape.Value;
            if (shape == Vector3.zero)
            {
                return;
            }

            // Being picked up or put down returns an item to its own scale, so the shape has to become that.
            if (TryGetComponent(out Item item))
            {
                item.SetRestScale(shape);
                item.ApplyRestScale();
            }

            if (!TryGetComponent(out MeshFilter paper))
            {
                return;
            }

            // What is stuck on it keeps its own size.
            Bounds model = paper.sharedMesh.bounds;
            if (_frontGrip.HasValue)
            {
                item.AttachmentPoint.localPosition = ParcelShape.FrontGrip(_frontGrip.Value, model, shape);
            }

            // Wrapped in the hand, it was put there before it had its size.
            ContainerItemDisplay.Reseat(item);

            if (_noteAnchor != null)
            {
                float fit = ParcelShape.NoteScale(Vector3.Scale(model.size, shape));
                _noteAnchor.localScale = new Vector3(fit / shape.x, fit / shape.y, fit / shape.z);
            }

            if (_label != null && _label.TryGetComponent(out MeshFilter sticker))
            {
                ParcelShape.PlaceSticker(sticker.transform, sticker.sharedMesh.bounds, model, shape);
            }
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new DisposalTagInteraction(this),
            new UnwrapInteraction(this),
        };

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (Destination != DisposalDestination.None)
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

        string IPersistentSetup.SetupKey => "disposal.parcel";

        string IPersistentSetup.CaptureSetup() => Destination == DisposalDestination.None
            ? null
            : JsonUtility.ToJson(new ParcelSetup { destination = _destination.Value });

        void IPersistentSetup.RestoreSetup(string json) => ServerSetDestination(string.IsNullOrEmpty(json)
            ? DisposalDestination.None
            : (DisposalDestination)JsonUtility.FromJson<ParcelSetup>(json).destination);

        /// <summary>
        /// Server: the paper comes off. Torn off in the hand, what was inside takes the parcel's place and shreds are left;
        /// <paramref name="cut"/> open by a box cutter, it all drops to the floor at the cutter's feet, and nothing is torn
        /// (/tg/ <c>post_unwrap_contents</c>).
        /// </summary>
        internal void ServerUnwrap(NetworkObject actor, bool cut = false)
        {
            if (!IsServerInitialized || !TryGetComponent(out Item parcel) || (!cut && parcel.Container == null))
            {
                return;
            }

            AttachedContainer from = cut ? null : parcel.Container;
            // One thing, or whatever a map maker filled it with.
            Item[] inside = _contents.Items.Where(item => item != null).ToArray();
            foreach (Item item in inside)
            {
                _contents.RemoveItem(item);
            }

            // The note comes away with the paper, after what was inside.
            Item note = TryGetComponent(out PaperMounts notes) ? notes.ServerRemoveParcelNote() : null;
            if (note != null)
            {
                inside = inside.Append(note).ToArray();
            }

            Vector3 at = actor != null ? actor.transform.position : transform.position;
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.DisposalUnwrapped, actor, actor, null, ActionVisibility.Public);
            }

            DisposalEffects.Play(cut ? DisposalAudioTrackIds.BoxCut : DisposalAudioTrackIds.UnwrapRip, at);
            if (!cut)
            {
                DisposalEffects.LeaveShreds(_shreds, at);
            }

            parcel.Delete();
            foreach (Item item in inside)
            {
                if (from == null || !from.AddItem(item))
                {
                    ItemLifecycle.ServerReleaseToWorld(item, at, Quaternion.identity, onSurface: true);
                }
            }
        }

        /// <summary>A held parcel is unwrapped by using it (/tg/ <c>delivery/attack_self</c>).</summary>
        private sealed class UnwrapInteraction : DelayedInteraction, IInteraction
        {
            private const float Seconds = 1.5f;

            private readonly Parcel _parcel;

            public UnwrapInteraction(Parcel parcel)
            {
                _parcel = parcel;
                Delay = Seconds;
            }

            public int Priority => 5;

            public override string GetName(InteractionEvent interactionEvent) => "Unwrap";

            public override Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _parcel != null && _parcel.TryGetComponent(out Item parcel)
                && HeldItems.IsItemInActorHands(interactionEvent?.Source, parcel);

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
        private sealed class ParcelSetup
        {
            public int destination;
        }
    }
}
