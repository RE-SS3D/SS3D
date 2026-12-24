using SS3D.Data;
using System;
using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using SS3D.Data.Generated;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// This allow a container to send back container related possible interactions,
    /// including viewing the content, storing, opening and others.
    /// It also handle some UI stuff, such as closing the UI for all clients when someone close the container.
    /// </summary>
    public class ContainerInteractive : NetworkedOpenable
    {
        public AttachedContainer attachedContainer;
        private Sprite _viewContainerIcon;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            if (attachedContainer.HasCustomInteraction)
            {
                return Array.Empty<IInteraction>();
            }

            List<IInteraction> interactions = new();

            Sprite takeIcon = Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Take);
            Sprite openIcon = Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Open);

            StoreInteraction storeInteraction = StoreInteraction.For(attachedContainer, interactionEvent);
            storeInteraction.Icon = takeIcon;

            TakeFirstInteraction takeFirstInteraction = new(attachedContainer)
            {
                Icon = takeIcon,
            };

            ViewContainerInteraction view = new(attachedContainer)
            {
                MaxDistance = attachedContainer.MaxDistance, Icon = _viewContainerIcon,
            };

            view.Icon = openIcon;

            // Pile or Normal the Store Interaction will always appear, but View only appears in Normal containers
            if (IsOpen() | !attachedContainer.OnlyStoreWhenOpen | !attachedContainer.IsOpenable)
            {
                if (attachedContainer.HasUi)
                {
                    interactions.Add(storeInteraction);
                    interactions.Add(view);
                }
                else
                {
                    interactions.Add(storeInteraction);
                    interactions.Add(takeFirstInteraction);
                }
            }

            if (!attachedContainer.IsOpenable)
            {
                return interactions.ToArray();
            }

            OpenInteraction openInteraction = new(attachedContainer)
            {
                Icon = openIcon,
            };

            openInteraction.OnOpenStateChanged += OpenStateChanged;
            interactions.Add(openInteraction);

            return interactions.ToArray();
        }

        protected override void OpenStateChanged(object sender, bool e)
        {
            base.OpenStateChanged(sender, e);
        }

        /// <summary>
        /// Recursively closes all container UI when the root container is closed.
        /// This is potentially very slow when there's a lot of containers and items as it calls get component for every items in every container.
        /// A faster solution could be to use unity game tag and to tag every object with a container as such.
        /// Keeping track in Container of the list of objects that are containers would make it really fast.
        /// </summary>
        private void CloseUis()
        {
            if (attachedContainer.OpenPanel != null)
            {
                attachedContainer.OpenPanel.Close();
            }

            // We check for each item if they are interactive containers.
            foreach(Item item in attachedContainer.Items)
            {
                ContainerInteractive[] containerInteractives = item.GameObject.GetComponents<ContainerInteractive>();
                // If the item is an interactive container, we call this method again on it.
                if (containerInteractives == null)
                {
                    continue;
                }

                foreach(ContainerInteractive c in containerInteractives)
                {
                    c.CloseUis();
                }
            }
        }

        protected override void SyncOpenState(bool oldVal, bool newVal, bool asServer)
        {
            base.SyncOpenState(oldVal, newVal, asServer);
            if (!newVal)
            {
                CloseUis();
            }
        }
    }
}