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
    /// Wets the held mop: it soaks up what's in a bucket, or is rinsed and wetted at a sink (cleaning.md §3). An empty bucket
    /// says so, as a dry mop does on a floor.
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

        public string GetGenericName() => "WetMop";

        public InteractionTier GetTier(InteractionEvent interactionEvent) => InteractionTier.Instant;

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        /// <summary>Something a mop can be wetted in: a sink, or an open container big enough for its head.</summary>
        public static bool IsWater(IInteractionTarget target)
        {
            return target is Sink || (target is SubstanceContainer container && container.TryGetComponent(out MopBucket _));
        }

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            return _mop != null && !_mop.IsSoaked && InteractionExtensions.RangeCheck(interactionEvent) && IsWater(interactionEvent.Target);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is Sink sink)
            {
                // Whatever it was soaked in goes down the drain.
                _mop.Container.Empty(MatterAccount.Supply);
                _mop.Container.Add(MatterAccount.Supply, CoreReagents.Water, _mop.Container.RemainingVolumeMl);
                sink.ServerRun();
                return false;
            }

            if (interactionEvent.Target is not SubstanceContainer bucket)
            {
                return false;
            }

            if (bucket.IsEmpty)
            {
                if (interactionEvent.Source.GetRootSource() is Hand hand && hand.GetComponentInParent<Entity>() is { } body
                    && SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Narrate(ActionMessageKeys.IsEmpty, null, body.NetworkObject, bucket.NetworkObject, ActionVisibility.TargetOnly);
                }

                return false;
            }

            bucket.TransferVolume(_mop.Container, _mop.Container.RemainingVolumeMl);
            CleaningSounds.ServerPlay(CleaningSounds.Slosh, bucket.transform.position, bucket.NetworkObject, 0.5f);
            return false;
        }
    }
}
