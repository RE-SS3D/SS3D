using FishNet.Object;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A roll of package wrapper (/tg/ <c>stack/package_wrap</c>): a sheet seals an item into a <see cref="Parcel"/> of its
    /// size, which ends up in a free hand. Bags aren't wrapped (cardboard boxes are), nor anything too heavy to lift.
    /// </summary>
    public sealed class PackageWrapper : MonoBehaviour, IInteractionSourceExtension
    {
        [SerializeField]
        [Tooltip("The parcel for each size class, smallest first.")]
        private ObjectAssetReference[] _parcels;

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            WrapInteraction wrap = new(this);
            foreach (IInteractionTarget target in targets)
            {
                if (target is Item && wrap.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, wrap));
                }
            }
        }

        private bool CanWrap(Item item, InteractionEvent interactionEvent) =>
            item != null && item.gameObject != gameObject && !item.TooHeavyToLift && !item.TryGetComponent(out IDisposalDelivery _)
            && (item.TryGetComponent(out WrappableBox _)
                || !item.GetComponentsInChildren<AttachedContainer>(true).Any(container => container.HasUi))
            && (item.Container == null || AssemblyToolCheck.IsItemInActorHands(interactionEvent.Source, item));

        /// <summary>
        /// Server: <paramref name="item"/> goes into a parcel: in the hand it was in, or, off the floor, into a free hand if
        /// there is one (/tg/ <c>put_in_hands</c>).
        /// </summary>
        private void ServerWrap(Item item, NetworkObject actor)
        {
            int size = Mathf.Clamp((int)item.SizeClass, 0, _parcels.Length - 1);
            if (!SubSystems.TryGet(out ItemSubSystem items) || !TryGetComponent(out Item roll))
            {
                return;
            }

            AttachedContainer from = item.Container;
            Vector3 at = item.transform.position;
            float yaw = item.transform.eulerAngles.y;
            if (from != null)
            {
                from.RemoveItem(item);
            }

            Item parcel = from != null
                ? items.SpawnItemInContainer(_parcels[size].Id, from)
                : items.SpawnItemAtRest(_parcels[size].Id, at, yaw);
            if (parcel == null || !parcel.TryGetComponent(out Parcel box) || !box.Contents.AddItem(item))
            {
                if (parcel != null)
                {
                    parcel.Delete();
                }

                if (from != null)
                {
                    from.AddItem(item);
                }

                return;
            }

            if (from == null)
            {
                ServerHandTo(actor, parcel);
            }

            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.DisposalWrapped, actor, parcel.NetworkObject, null, ActionVisibility.Public);
            }

            roll.TryConsume(1);
        }

        /// <summary>Server: <paramref name="parcel"/> off the floor into a free hand; with none it stays where it is.</summary>
        private static void ServerHandTo(NetworkObject actor, Item parcel)
        {
            Hands hands = actor != null ? actor.GetComponentInChildren<Hands>() : null;
            Hand free = hands != null
                ? hands.PlayerHands.FirstOrDefault(hand => hand != null && hand.IsEmpty() && hands.CanSelectHand(hand))
                : null;
            if (free != null)
            {
                free.Container.AddItem(parcel);
            }
        }

        private sealed class WrapInteraction : IInteraction
        {
            private readonly PackageWrapper _wrapper;

            public WrapInteraction(PackageWrapper wrapper) => _wrapper = wrapper;

            public int Priority => 35;

            public string GetName(InteractionEvent interactionEvent) => "Wrap";

            public string GetGenericName() => "Wrap";

            public Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _wrapper != null && interactionEvent.Target is Item item && _wrapper.CanWrap(item, interactionEvent)
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && interactionEvent.Target is Item item)
                {
                    _wrapper.ServerWrap(item, DisposalActor.Of(interactionEvent));
                }

                return false;
            }
        }
    }
}
