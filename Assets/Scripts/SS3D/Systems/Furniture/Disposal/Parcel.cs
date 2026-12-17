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
using SS3D.Systems.Assembly;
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
    public sealed class Parcel : NetworkActor, IInteractionTarget, IExamineContentProvider, IPersistentSetup, IDisposalDelivery
    {
        [SerializeField] private AttachedContainer _contents;

        [SerializeField, Tooltip("On top, holding the note's mount; rescaled so the sheet keeps its own shape.")]
        private Transform _noteAnchor;

        private readonly SyncVar<byte> _destination = new();

        /// <summary>The scale its contents give it; zero until the server has measured them.</summary>
        private readonly SyncVar<Vector3> _shape = new();

        public AttachedContainer Contents => _contents;

        /// <summary><see cref="DisposalDestination.None"/> until tagged.</summary>
        public DisposalDestination Destination => (DisposalDestination)_destination.Value;

        public void ServerSetDestination(DisposalDestination destination) => _destination.Value = (byte)destination;

        protected override void OnAwake()
        {
            base.OnAwake();
            _shape.OnChange += (_, _, _) => ApplyShape();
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

            if (_noteAnchor != null && TryGetComponent(out MeshFilter paper))
            {
                float fit = ParcelShape.NoteScale(Vector3.Scale(paper.sharedMesh.bounds.size, shape));
                _noteAnchor.localScale = new Vector3(fit / shape.x, fit / shape.y, fit / shape.z);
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
        }

        string IPersistentSetup.SetupKey => "disposal.parcel";

        string IPersistentSetup.CaptureSetup() => Destination == DisposalDestination.None
            ? null
            : JsonUtility.ToJson(new ParcelSetup { destination = _destination.Value });

        void IPersistentSetup.RestoreSetup(string json) => ServerSetDestination(string.IsNullOrEmpty(json)
            ? DisposalDestination.None
            : (DisposalDestination)JsonUtility.FromJson<ParcelSetup>(json).destination);

        /// <summary>Server: the paper comes off, and what was inside takes the parcel's place.</summary>
        private void ServerUnwrap(NetworkObject actor)
        {
            if (!IsServerInitialized || !TryGetComponent(out Item parcel) || parcel.Container == null)
            {
                return;
            }

            AttachedContainer from = parcel.Container;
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

            DisposalEffects.Play(DisposalAudioTrackIds.UnwrapRip, at);
            parcel.Delete();
            foreach (Item item in inside)
            {
                if (!from.AddItem(item))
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

            public override string GetGenericName() => "Unwrap";

            public override Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _parcel != null && _parcel.TryGetComponent(out Item parcel)
                && AssemblyToolCheck.IsItemInActorHands(interactionEvent?.Source, parcel);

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
