using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Interactions
{
    public class StoreInteraction : IInteraction, IPlaceInteraction, IClientInteractionSource
    {
        public string Name;
        public Sprite Icon;
        private readonly AttachedContainer _attachedContainer;

        public StoreInteraction(AttachedContainer attachedContainer)
        {
            _attachedContainer = attachedContainer;
        }

        /// <summary>
        /// Storing what the source of <paramref name="interactionEvent"/> holds: in the menu only when that is
        /// <see cref="INotStoredByClick"/>, so a click opens the container instead, and when the source is the hand itself:
        /// the HUD's own clicks store by <see cref="ItemStorage.TryFindStoreTarget"/>.
        /// </summary>
        public static StoreInteraction For(AttachedContainer container, InteractionEvent interactionEvent) =>
            interactionEvent != null && (interactionEvent.Source is Hand || interactionEvent.Source.GetComponent<INotStoredByClick>() != null)
                ? new MenuOnlyStoreInteraction(container)
                : new StoreInteraction(container);

        /// <summary>
        /// Above View/Open/Take (25) and shutting an open locker (26): Store is only viable with an item in hand
        /// that fits, and then a plain click on the container should put it in. The tie used to resolve by an
        /// unstable sort, so the click often opened or viewed the container instead.
        /// </summary>
        public int Priority => 27;

        public string GetName(InteractionEvent interactionEvent)
        {
            return "Store in " + _attachedContainer.ContainerName;
        }

        public InteractionId Id => InteractionId.Of(GetType(), "Store:" + _attachedContainer.ContainerName);

        public Sprite GetIcon(InteractionEvent interactionEvent)
        {
            return Icon ? Icon : Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Discard);
        }

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (!InteractionExtensions.RangeCheck(interactionEvent))
            {
                return false;
            }

            IInteractionSource source = interactionEvent.Source;

            if (source is not IGameObjectProvider sourceGameObjectProvider)
            {
                return false;
            }

            Hands hands = sourceGameObjectProvider.GameObject.GetComponentInParent<Hands>();

            if (!hands || !_attachedContainer)
            {
                return false;
            }

            if (!_attachedContainer.IsAccessibleBy(hands.GetComponentInParent<HumanInventory>()))
            {
                return false;
            }

            IStorageAccessGate gate = _attachedContainer.GetComponentInParent<IStorageAccessGate>();
            if (gate != null && !gate.AllowsStorageAccess)
            {
                return false;
            }

            Item item = source is Hand hand ? hand.ItemInHand : source.GetComponent<Item>();

            if (!item)
            {
                return false;
            }

            return !hands.SelectedHand.IsEmpty() && CanStore(item, _attachedContainer);
        }

        private bool CanStore(Item item, AttachedContainer target)
        {
            return target.CanContainItem(item);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            IInteractionSource source = interactionEvent.Source;

            if (source is IGameObjectProvider sourceGameObjectProvider)
            {
                Hands hands = sourceGameObjectProvider.GameObject.GetComponentInParent<Hands>();
                Item item = hands.SelectedHand.ItemInHand;

                // Move only the item being stored — the hand may still hold other items via other slots.
                hands.SelectedHand.Container.RemoveItem(item);
                _attachedContainer.AddItem(item);
                StorageAudio.ServerPlayRustle(hands.SelectedHand.Container, _attachedContainer);
            }

            return false;
        }
    }

    /// <summary>The store entry that a plain click never runs, for an item that is <see cref="INotStoredByClick"/>.</summary>
    public sealed class MenuOnlyStoreInteraction : StoreInteraction, IMenuOnlyInteraction
    {
        public MenuOnlyStoreInteraction(AttachedContainer attachedContainer)
            : base(attachedContainer)
        {
        }
    }
}
