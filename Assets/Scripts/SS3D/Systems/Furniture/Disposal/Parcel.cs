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
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A wrapped parcel (design disposal.md §4, /tg/ <c>obj/item/delivery</c>): one item sealed in paper, carrying the
    /// destination a destination tagger stuck on it. Sort junctions read that, and nothing else.
    /// </summary>
    public sealed class Parcel : NetworkActor, IInteractionTarget, IExamineContentProvider, IPersistentSetup, IDisposalDelivery
    {
        [SerializeField] private AttachedContainer _contents;

        private readonly SyncVar<byte> _destination = new();

        public AttachedContainer Contents => _contents;

        /// <summary><see cref="DisposalDestination.None"/> until tagged.</summary>
        public DisposalDestination Destination => (DisposalDestination)_destination.Value;

        public void ServerSetDestination(DisposalDestination destination) => _destination.Value = (byte)destination;

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new TagInteraction(this),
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
            Item inside = _contents.Items.FirstOrDefault(item => item != null);
            if (inside != null)
            {
                _contents.RemoveItem(inside);
            }

            Vector3 at = actor != null ? actor.transform.position : transform.position;
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.DisposalUnwrapped, actor, actor, null, ActionVisibility.Public);
            }

            DisposalEffects.Play(DisposalAudioTrackIds.UnwrapRip, at);
            parcel.Delete();
            if (inside != null && !from.AddItem(inside))
            {
                ItemLifecycle.ServerReleaseToWorld(inside, at, Quaternion.identity, onSurface: true);
            }
        }

        /// <summary>A destination tagger on a parcel sets its tag (/tg/ <c>delivery/item_interaction</c>).</summary>
        private sealed class TagInteraction : IInteraction
        {
            private readonly IDisposalDelivery _parcel;

            public TagInteraction(IDisposalDelivery parcel) => _parcel = parcel;

            public int Priority => 35;

            public string GetName(InteractionEvent interactionEvent) => "Tag parcel";

            public string GetGenericName() => "Tag parcel";

            public Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _parcel is UnityEngine.Object thing && thing != null && InteractionExtensions.RangeCheck(interactionEvent)
                && Tagger(interactionEvent) != null;

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                DestinationTagger tagger = Tagger(interactionEvent);
                if (tagger == null || _parcel is not UnityEngine.Object tagged || tagged == null)
                {
                    return false;
                }

                // /tg/: a parcel already bound there takes no notice.
                if (_parcel.Destination == tagger.Destination)
                {
                    return false;
                }

                _parcel.ServerSetDestination(tagger.Destination);
                DisposalEffects.Play(DisposalAudioTrackIds.TaggerBeep, _parcel.NetworkObject.transform.position);
                NetworkObject actor = DisposalActor.Of(interactionEvent);
                if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Tell(ActionMessageKeys.DisposalTagShown, actor,
                        DisposalDestinations.NameOf(tagger.Destination).ToUpperInvariant());
                }

                return false;
            }

            private static DestinationTagger Tagger(InteractionEvent interactionEvent)
            {
                Item held = AssemblyToolCheck.GetHeldItem(interactionEvent);
                return held != null && held.TryGetComponent(out DestinationTagger tagger) ? tagger : null;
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
