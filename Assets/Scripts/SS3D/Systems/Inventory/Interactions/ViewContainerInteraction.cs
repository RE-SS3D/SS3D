using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Inventory.Interactions
{
    public class ViewContainerInteraction : IInteraction, IClientInteractionSource
    {
        public string Name;
        public Sprite Icon;

        public float MaxDistance { get; set; }

        public readonly AttachedContainer AttachedContainer;

        public int Priority => 25;

        public ViewContainerInteraction(AttachedContainer attachedContainer)
        {
            AttachedContainer = attachedContainer;
        }

        public string GetName(InteractionEvent interactionEvent)
        {
            ContainerViewer viewer = interactionEvent.Source?.GetActorComponent<ContainerViewer>();
            bool isOpen = AttachedContainer != null && (AttachedContainer.OpenPanel != null || (viewer != null && viewer.HasContainer(AttachedContainer)));
            return (isOpen ? "Close " : "View ") + AttachedContainer.ContainerName;
        }

        public InteractionId Id => InteractionId.Of(GetType(), "View:" + AttachedContainer.ContainerName);

        public Sprite GetIcon(InteractionEvent interactionEvent)
        {
            return Icon ? Icon : Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Open);
        }

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (!InteractionExtensions.RangeCheck(interactionEvent))
            {
                return false;
            }

            if (AttachedContainer == null)
            {
                return false;
            }

            if (!AllowsStorageAccess(AttachedContainer))
            {
                return false;
            }

            var containerViewer = interactionEvent.Source.GetActorComponent<ContainerViewer>();

            if (containerViewer == null)
            {
                return false;
            }

            Entity entity = interactionEvent.Source.GetActorComponent<Entity>();

            if (entity == null || !entity.TryGetComponent(out Hands hands) || hands.SelectedHand == null)
            {
                return false;
            }

            if (!AttachedContainer.IsAccessibleBy(interactionEvent.Source.GetActorComponent<HumanInventory>()))
            {
                return false;
            }

            // Clicking an already-open world container toggles it closed on the server (Start checks HasContainer).
            return hands.SelectedHand.CanInteract(AttachedContainer.gameObject);
        }

        private static bool AllowsStorageAccess(AttachedContainer container)
        {
            IStorageAccessGate gate = container.GetComponentInParent<IStorageAccessGate>();
            return gate == null || gate.AllowsStorageAccess;
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            var containerViewer = interactionEvent.Source.GetActorComponent<ContainerViewer>();

            if (containerViewer.HasContainer(AttachedContainer))
            {
                containerViewer.CloseContainerUI(AttachedContainer);
            }
            else
            {
                containerViewer.ShowContainerUI(AttachedContainer);
            }

            return false;
        }
    }
}