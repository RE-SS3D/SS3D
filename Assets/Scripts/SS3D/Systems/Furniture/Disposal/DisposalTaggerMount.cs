using FishNet.Object;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A disposal unit's tagger mount (design disposal.md §2, /tg/ <c>bin/mounted_tagger</c>): a destination tagger hangs
    /// on its side until someone takes it back. It only holds it; nothing about a flush reads it.
    /// </summary>
    public sealed class DisposalTaggerMount : InteractionTargetBehaviour, IExamineContentProvider
    {
        [SerializeField] private AttachedContainer _slot;

        /// <summary>The tagger hanging there, or null.</summary>
        public Item Tagger => _slot != null ? _slot.Items.FirstOrDefault(item => item != null) : null;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new HangInteraction(this), new TakeInteraction(this) };

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            (string key, string fallback) = Tagger != null
                ? (DisposalExamineKeys.TaggerMounted, DisposalExamineKeys.TaggerMountedFallback)
                : (DisposalExamineKeys.TaggerMountEmpty, DisposalExamineKeys.TaggerMountEmptyFallback);
            sections?.Add(new ExamineSection(ExamineText.Get(key, fallback)));
        }

        /// <summary>Server: the unit is coming off the floor, so what hangs on it falls.</summary>
        public void ServerDrop()
        {
            Item tagger = Tagger;
            if (tagger != null)
            {
                _slot.RemoveItem(tagger);
                ItemLifecycle.ServerReleaseToWorld(tagger, transform.position, Quaternion.identity, onSurface: true);
            }
        }

        private void ServerHang(Hand hand, Item tagger)
        {
            NetworkObject actor = hand.GetComponentInParent<NetworkObject>();
            if (Tagger != null)
            {
                Say(ActionMessageKeys.DisposalTaggerThere, actor, warn: true);
                return;
            }

            tagger.GiveOwnership(null);
            hand.Container.RemoveItem(tagger);
            if (!_slot.AddItem(tagger))
            {
                hand.Container.AddItem(tagger);
                return;
            }

            Say(ActionMessageKeys.DisposalTaggerHung, actor);
        }

        private void ServerTake(Hand hand)
        {
            Item tagger = Tagger;
            if (tagger == null || !hand.IsEmpty())
            {
                return;
            }

            hand.Pickup(tagger);
            Say(ActionMessageKeys.DisposalTaggerTaken, hand.GetComponentInParent<NetworkObject>());
        }

        private static void Say(string key, NetworkObject actor, bool warn = false)
        {
            if (actor == null || !SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                return;
            }

            if (warn)
            {
                messages.Warn(key, actor);
            }
            else
            {
                messages.Narrate(key, actor, actor, null, ActionVisibility.Public);
            }
        }

        private static Hand HandOf(InteractionEvent interactionEvent) => interactionEvent.Source?.GetRootSource() as Hand;

        /// <summary>Radial menu only (/tg/'s right click): a plain click with the tagger still throws it away.</summary>
        private sealed class HangInteraction : IInteraction, IHeldItemInteraction, IMenuOnlyInteraction
        {
            private readonly DisposalTaggerMount _mount;

            public HangInteraction(DisposalTaggerMount mount) => _mount = mount;

            public int Priority => 6;

            public string GetName(InteractionEvent interactionEvent) => "Hang tagger";

            public string GetGenericName() => "HangTagger";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.ContainerStore);

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                Hand hand = HandOf(interactionEvent);
                return _mount != null && hand != null && interactionEvent.Source is Item held && held == hand.ItemInHand
                    && held.TryGetComponent(out DestinationTagger _) && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _mount._slot.IsServerInitialized)
                {
                    _mount.ServerHang(HandOf(interactionEvent), (Item)interactionEvent.Source);
                }

                return false;
            }
        }

        private sealed class TakeInteraction : IInteraction, IMenuOnlyInteraction
        {
            private readonly DisposalTaggerMount _mount;

            public TakeInteraction(DisposalTaggerMount mount) => _mount = mount;

            public int Priority => 3;

            public string GetName(InteractionEvent interactionEvent) => "Take tagger";

            public string GetGenericName() => "TakeTagger";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                Hand hand = HandOf(interactionEvent);
                return _mount != null && hand != null && hand.IsEmpty() && _mount.Tagger != null
                    && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _mount._slot.IsServerInitialized)
                {
                    _mount.ServerTake(HandOf(interactionEvent));
                }

                return false;
            }
        }
    }
}
