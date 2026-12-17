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
    /// size, which ends up in a free hand. Bags aren't wrapped (cardboard boxes are), nor anything too heavy to lift. Three
    /// sheets seal a shut, unbolted crate or locker (<see cref="FurnitureParcel"/>).
    /// </summary>
    public sealed class PackageWrapper : MonoBehaviour, IInteractionSourceExtension
    {
        [SerializeField]
        [Tooltip("The parcel for each size class, smallest first.")]
        private ObjectAssetReference[] _parcels;

        [SerializeField]
        [Tooltip("The cardboard tube a used-up roll leaves.")]
        private ObjectAssetReference _core;

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            WrapInteraction wrap = new(this);
            foreach (IInteractionTarget target in targets)
            {
                if (target is Item && wrap.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, wrap));
                }
                else if (target is FurnitureParcel furniture)
                {
                    WrapFurnitureInteraction large = new(this, furniture);
                    if (large.CanInteract(context.WithTarget(target)))
                    {
                        interactions.Add(new InteractionEntry(target, large));
                    }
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

            ServerUse(roll, 1, actor);
        }

        /// <summary>
        /// Server: takes <paramref name="sheets"/> off <paramref name="roll"/>, false when it hasn't that many. The last leaves
        /// the roll's cardboard tube where <paramref name="actor"/> stands (/tg/ <c>c_tube</c>).
        /// </summary>
        private bool ServerUse(Item roll, int sheets, NetworkObject actor)
        {
            bool last = roll.StackCount == sheets;
            Vector3 at = actor != null ? actor.transform.position : roll.transform.position;
            if (!roll.TryConsume(sheets))
            {
                return false;
            }

            if (last && SubSystems.TryGet(out ItemSubSystem items))
            {
                items.SpawnItemAtRest(_core.Id, at, Random.value * 360f);
            }

            return true;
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

        /// <summary>Server: the paper goes round the crate, locker or canister, or the actor is told why it can't.</summary>
        private void ServerWrap(FurnitureParcel furniture, NetworkObject actor)
        {
            if (!TryGetComponent(out Item roll) || !SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                return;
            }

            if (furniture.Bolted)
            {
                // A canister is held by its port, not by bolts.
                string why = furniture.TryGetComponent(out CanisterPortFastener _)
                    ? ActionMessageKeys.DisposalWrapFastened
                    : ActionMessageKeys.DisposalWrapBolted;
                messages.Warn(why, actor, item: furniture.NetworkObject);
                return;
            }

            if (!ServerUse(roll, FurnitureParcel.Sheets, actor))
            {
                messages.Warn(ActionMessageKeys.DisposalWrapPaper, actor, item: furniture.NetworkObject);
                return;
            }

            furniture.ServerWrap();
            if (actor != null)
            {
                messages.Narrate(ActionMessageKeys.DisposalWrapped, actor, furniture.NetworkObject, null,
                    ActionVisibility.Public);
            }
        }

        /// <summary>
        /// Wraps a shut crate or locker, or a canister. On a bolted crate or locker it only shows in the menu, where it says why
        /// not, so that a click still opens it (/tg/ passes the click on). A fastened canister answers the click itself:
        /// what would take it otherwise is its valve.
        /// </summary>
        private sealed class WrapFurnitureInteraction : IInteraction
        {
            private readonly PackageWrapper _wrapper;
            private readonly FurnitureParcel _furniture;

            public WrapFurnitureInteraction(PackageWrapper wrapper, FurnitureParcel furniture)
            {
                _wrapper = wrapper;
                _furniture = furniture;
            }

            public int Priority =>
                _furniture != null && _furniture.Bolted && !_furniture.TryGetComponent(out CanisterPortFastener _) ? 5 : 45;

            public string GetName(InteractionEvent interactionEvent) => "Wrap";

            public string GetGenericName() => "Wrap";

            public Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _wrapper != null && _furniture != null && !_furniture.Wrapped && !_furniture.Stowed && _furniture.Closed
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _wrapper.ServerWrap(_furniture, DisposalActor.Of(interactionEvent));
                }

                return false;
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
