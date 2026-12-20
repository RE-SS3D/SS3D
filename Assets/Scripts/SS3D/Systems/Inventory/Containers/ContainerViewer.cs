#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// This handles displaying and removing containers UI that are not part of the inventory of the player, such as a toolbox's container.
    /// </summary>
    public class ContainerViewer : NetworkActor
    {
        public delegate void ContainerEventHandler(AttachedContainer container);

        public event ContainerEventHandler OnContainerOpened;

        public event ContainerEventHandler OnContainerClosed;

        private float _nextAccessCheck;

        /// <summary>
        /// Container with their UI displayed to the player.
        /// </summary>
        private readonly List<AttachedContainer> _displayedContainers = new();

        // Reference to the player's inventory.
        public HumanInventory inventory;

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<ContainerViewer>.Register(this);
        }

        protected override void OnDisabled()
        {
            SceneRegistry<ContainerViewer>.Unregister(this);
            base.OnDisabled();
        }

        // No UI lookup here — Systems-layer code must not depend on a UI assembly. The UI side
        // (StoragePanelHost, via MainHudSubSystem's existing local-player tracking) discovers this
        // ContainerViewer and subscribes to OnContainerOpened/OnContainerClosed itself.

        public override void OnStartServer()
        {
            base.OnStartServer();

            // The displayed-container list lives on the server, so the range check that closes
            // out-of-reach containers runs there too (a dedicated server has no owning client).
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
        }

        public override void OnStopServer()
        {
            while (_displayedContainers.Count > 0)
            {
                int last = _displayedContainers.Count - 1;
                AttachedContainer container = _displayedContainers[last];
                _displayedContainers.RemoveAt(last);
                if (container != null && container.IsServerInitialized && FishNet.InstanceFinder.IsServerStarted)
                {
                    SetOpenState(container.gameObject, false);
                }
            }

            base.OnStopServer();
        }

        /// <summary>
        /// On containers having OpenWhenContainerViewed set true in AttachedContainer, this set the containers state appropriately.
        /// If the container belongs to another Inventory, it's already opened, and therefore it does nothing.
        /// If this Inventory is the first to have it, it triggers the open animation of the object.
        /// If this Inventory is the last to have it, it closes the container.
        /// </summary>
        /// <param name="containerObject"> The container's game object belonging to this inventory.</param>
        /// <param name="state"> The state to set in the container, true is opened and false is closed.</param>
        [Server]
        private void SetOpenState(GameObject containerObject, bool state)
        {
            if (containerObject == null || !containerObject.TryGetComponent(out AttachedContainer container))
            {
                return;
            }

            if (!container.OpenWhenContainerViewed || container.ContainerInteractive == null)
            {
                return;
            }

            if (!state && IsViewedByAny(container))
            {
                return;
            }

            container.ContainerInteractive.SetOpenState(state);
        }

        private static bool IsViewedByAny(AttachedContainer container)
        {
            IReadOnlyList<ContainerViewer> viewers = SceneRegistry<ContainerViewer>.All;
            for (int i = 0; i < viewers.Count; i++)
            {
                ContainerViewer viewer = viewers[i];
                if (viewer != null && viewer.HasContainer(container))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>How many containers this player has open (server).</summary>
        public int DisplayedContainerCount => _displayedContainers.Count;

        /// <summary>
        /// Does the player have the UI opened for a specific container ?
        /// </summary>
        public bool HasContainer(AttachedContainer container)
        {
            return _displayedContainers.Contains(container);
        }

        public bool CanModifyContainer(AttachedContainer container)
        {
            // TODO: This root transform check might allow you to take out your own organs down the road O_O
            return _displayedContainers.Contains(container) || container.transform.root == transform;
        }

        [TargetRpc]
        private void TargetOpenContainer(NetworkConnection target, AttachedContainer container)
        {
            OnContainerOpened?.Invoke(container);
        }

        /// <summary>
        /// Client request to open a container's UI (HUD open buttons, pockets, nested panels).
        /// The server checks the container is reachable before opening it.
        /// </summary>
        [AuthorityCheck(AuthorityKind.Revalidated)]
        [ServerRpc]
        public void CmdShowContainerUI(AttachedContainer container)
        {
            if (container == null || !CanOpen(container))
            {
                return;
            }

            ShowContainerUI(container);
        }

        /// <summary>
        /// Make this inventory open an container.
        /// </summary>
        [Server]
        public void ShowContainerUI(AttachedContainer attachedContainer)
        {
            if (!_displayedContainers.Contains(attachedContainer))
            {
                _displayedContainers.Add(attachedContainer);
                SetOpenState(attachedContainer.gameObject, true);
            }

            NetworkConnection client = Owner;
            if (client != null)
            {
                TargetOpenContainer(client, attachedContainer);
            }
        }

        [Server]
        private bool CanOpen(AttachedContainer container)
        {
            if (!container.IsAccessibleBy(inventory != null ? inventory : GetComponent<HumanInventory>()))
            {
                return false;
            }

            IStorageAccessGate gate = container.GetComponentInParent<IStorageAccessGate>();
            if (gate != null && !gate.AllowsStorageAccess)
            {
                return false;
            }

            if (container.transform.root == transform.root)
            {
                return true;
            }

            Hands hands = GetComponent<Hands>();
            return hands != null && hands.SelectedHand != null && hands.SelectedHand.CanInteract(container.gameObject);
        }

        /// <summary>Closes every container this player has open, telling the owning client.</summary>
        [Server]
        public void CloseAllContainerUI()
        {
            for (int i = _displayedContainers.Count - 1; i >= 0; i--)
            {
                AttachedContainer container = _displayedContainers[i];
                if (container == null)
                {
                    _displayedContainers.RemoveAt(i);
                    continue;
                }

                CloseContainerUI(container);
            }
        }

        /// <summary>
        /// Removes a container from the list of visible containers UI.
        /// </summary>
        [Server]
        public void CloseContainerUI(AttachedContainer container)
        {
            if (_displayedContainers.Remove(container))
            {
                SetOpenState(container.gameObject, false);
                NetworkConnection client = Owner;
                if (client != null)
                {
                    TargetCloseContainer(client, container);
                }
            }
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            float time = Time.time;
            if (!(time > _nextAccessCheck))
            {
                return;
            }

            // Before any work: a check that throws must not run again next frame.
            _nextAccessCheck = time + 0.5f;

            // Remove all containers from the inventory that can't be interacted with anymore.
            Hands hands = GetComponent<Hands>();
            if (hands == null)
            {
                // A body without hands (dead: Human disposes them) can reach nothing.
                CloseAllContainerUI();
                return;
            }

            for (int i = 0; i < _displayedContainers.Count; i++)
            {
                AttachedContainer attachedContainer = _displayedContainers[i];
                if (attachedContainer == null)
                {
                    _displayedContainers.RemoveAt(i);
                    i--;
                    continue;
                }

                if (hands.SelectedHand && hands.SelectedHand.CanInteract(attachedContainer.gameObject))
                {
                    continue;
                }

                CloseContainerUI(attachedContainer);
                i--;
            }
        }

        [AuthorityCheck(AuthorityKind.ServerDerived)]
        [ServerRpc]
        public void CmdContainerClose(AttachedContainer container)
        {
            CloseContainerUI(container);
        }

        [TargetRpc]
        private void TargetCloseContainer(NetworkConnection target, AttachedContainer container)
        {
            OnContainerClosed?.Invoke(container);
        }

    }
}
