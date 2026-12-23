using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Wets the held mop, a dip's worth a click (<see cref="Mop.TilesPerDip"/>): it soaks up what's in a bucket, or takes water
    /// at a sink, which rinses out anything else first (cleaning.md §3). An empty bucket says so, and so does a soaked mop: it
    /// is still offered then, or Drop would put the mop down on the bucket.
    /// </summary>
    public sealed class WetMopInteraction : IInteraction, IInteractionTierProvider
    {
        private readonly Mop _mop;

        public WetMopInteraction(Mop mop)
        {
            _mop = mop;
        }

        // Over Pour and Transfer, and whatever else a bucket or a sink offers a full hand.
        public int Priority => 45;

        public string GetName(InteractionEvent interactionEvent) => "Wet mop";

        public InteractionTier GetTier(InteractionEvent interactionEvent) => InteractionTier.Instant;

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        /// <summary>Something a mop can be wetted in: a sink, or an open container big enough for its head.</summary>
        public static bool IsWater(IInteractionTarget target)
        {
            return target is Sink || (target is SubstanceContainer container && container.TryGetComponent(out MopBucket _));
        }

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            return _mop != null && InteractionExtensions.RangeCheck(interactionEvent) && IsWater(interactionEvent.Target);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is Sink sink)
            {
                if (_mop.Container.CurrentVolumeMl - _mop.Container.GetVolume(CoreReagents.Water) > SubstanceConstants.VolumeEpsilonMl)
                {
                    _mop.Container.Empty(MatterAccount.Supply);
                }

                if (_mop.IsSoaked)
                {
                    Tell(interactionEvent, PourLines.IsFull, _mop.NetworkObject);
                    return false;
                }

                _mop.Container.Add(MatterAccount.Supply, CoreReagents.Water, _mop.DipMl);
                sink.ServerRun();
                return false;
            }

            if (interactionEvent.Target is not SubstanceContainer bucket)
            {
                return false;
            }

            if (_mop.IsSoaked || bucket.IsEmpty)
            {
                Tell(interactionEvent, _mop.IsSoaked ? PourLines.IsFull : PourLines.IsEmpty, _mop.IsSoaked ? _mop.NetworkObject : bucket.NetworkObject);
                return false;
            }

            bucket.TransferVolume(_mop.Container, _mop.DipMl);
            CleaningSounds.ServerPlay(CleaningSounds.Slosh, bucket.transform.position, bucket.NetworkObject, 0.5f);
            return false;
        }

        private static void Tell(InteractionEvent interactionEvent, string key, NetworkObject about)
        {
            if (interactionEvent.Source.GetRootSource() is Hand hand && hand.GetComponentInParent<Entity>() is { } body
                && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, null, body.NetworkObject, about, ActionVisibility.TargetOnly);
            }
        }
    }
}
