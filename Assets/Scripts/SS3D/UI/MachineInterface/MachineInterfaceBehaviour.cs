using FishNet.Connection;
using FishNet.Managing.Server;
using FishNet.Object;
using FishNet.Transporting;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile.MapEditor;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    public abstract class MachineInterfaceBehaviour : InteractionTargetNetworkBehaviour, IMachineInterfaceProvider, IMachineInterfaceClientBridge, IUseTarget
    {
        private readonly HashSet<NetworkConnection> _viewers = new();

        public abstract string InterfaceId { get; }

        protected NetworkConnection LastControlConnection { get; private set; }

        NetworkObject IMachineInterfaceProvider.NetworkObject => NetworkObject;

        /// <summary>
        /// A console: /tg/'s terminal sounds play as its screen opens and closes and as its buttons are pressed
        /// (<see cref="ConsoleAudio"/>). Off for machine panels such as vents, APCs and vendors, and for an unpowered
        /// console.
        /// </summary>
        protected virtual bool IsConsole => false;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            return new IInteraction[] { new OpenMachineInterfaceInteraction() };
        }

        public void SetControl(byte controlId, bool value)
        {
            CmdSetControl(controlId, value);
        }

        public void SetNumericControl(byte controlId, float delta)
        {
            CmdSetNumericControl(controlId, delta);
        }

        public void SetActionControl(byte controlId, int value)
        {
            CmdSetActionControl(controlId, value);
        }

        public void RequestClose()
        {
            CmdCloseInterface();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerManager.OnRemoteConnectionState += HandleRemoteConnectionState;
        }

        public override void OnStopServer()
        {
            ServerManager.OnRemoteConnectionState -= HandleRemoteConnectionState;

            foreach (NetworkConnection viewer in _viewers)
            {
                if (viewer.IsValid)
                {
                    TargetCloseInterface(viewer);
                }
            }

            _viewers.Clear();
            ReleaseTickSubscription();
            base.OnStopServer();
        }

        [Server]
        public void ServerHandleOpenRequest(InteractionEvent interactionEvent)
        {
            if (!TryResolveViewerConnection(interactionEvent.Source, out NetworkConnection conn))
            {
                Debug.LogWarning("Could not resolve viewer connection for machine interface open request.", this);
                return;
            }

            if (!ValidateViewer(conn, interactionEvent))
            {
                return;
            }

            if (!ServerAllowOpen(interactionEvent))
            {
                return;
            }

            OpenInterfaceForViewer(conn);
        }

        [AuthorityCheck(AuthorityKind.Viewer)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdSetControl(byte controlId, bool value, NetworkConnection conn = null)
        {
            if (conn == null || !conn.IsValid || !_viewers.Contains(conn))
            {
                return;
            }

            LastControlConnection = conn;
            MapEditorSetupTracker.Track(conn, () => ApplyControl(controlId, value), gameObject);
            LastControlConnection = null;
            PlayKeyPress();
        }

        [AuthorityCheck(AuthorityKind.Viewer)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdSetNumericControl(byte controlId, float delta, NetworkConnection conn = null)
        {
            if (conn == null || !conn.IsValid || !_viewers.Contains(conn) || !RpcInput.IsFinite(delta))
            {
                return;
            }

            LastControlConnection = conn;
            MapEditorSetupTracker.Track(conn, () => ApplyNumericControl(controlId, delta), gameObject);
            LastControlConnection = null;
            PlayKeyPress();
        }

        [AuthorityCheck(AuthorityKind.Viewer)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdSetActionControl(byte controlId, int value, NetworkConnection conn = null)
        {
            if (conn == null || !conn.IsValid || !_viewers.Contains(conn))
            {
                return;
            }

            LastControlConnection = conn;
            MapEditorSetupTracker.Track(conn, () => ApplyActionControl(controlId, value), gameObject);
            LastControlConnection = null;
            PlayKeyPress();
        }

        [AuthorityCheck(AuthorityKind.Viewer)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdCloseInterface(NetworkConnection conn = null)
        {
            if (conn == null || !conn.IsValid)
            {
                return;
            }

            if (_viewers.Remove(conn) && IsConsole)
            {
                ConsoleAudio.ServerPlay(ConsoleAudio.TerminalOff, transform.position);
            }

            TargetCloseInterface(conn);

            if (_viewers.Count == 0)
            {
                ReleaseTickSubscription();
            }
        }

        protected abstract bool ApplyControl(byte controlId, bool value);

        private void PlayKeyPress()
        {
            if (IsConsole)
            {
                ConsoleAudio.ServerPlayKeyPress(transform.position);
            }
        }

        /// <summary>
        /// Server: a last say on an open request that passed the range check, e.g. an electrified machine that shocks
        /// whoever reaches for it instead of opening. Default: allow.
        /// </summary>
        [Server]
        protected virtual bool ServerAllowOpen(InteractionEvent interactionEvent) => true;

        /// <summary>The connections with this interface open, for per-viewer checks (range, tool in hand).</summary>
        protected IReadOnlyCollection<NetworkConnection> Viewers => _viewers;

        /// <summary>Server: closes the interface for one viewer, as if they had pressed close.</summary>
        [Server]
        protected void ServerCloseForViewer(NetworkConnection conn)
        {
            if (conn == null || !_viewers.Remove(conn))
            {
                return;
            }

            if (IsConsole)
            {
                ConsoleAudio.ServerPlay(ConsoleAudio.TerminalOff, transform.position);
            }

            if (conn.IsValid)
            {
                TargetCloseInterface(conn);
            }

            if (_viewers.Count == 0)
            {
                ReleaseTickSubscription();
            }
        }

        protected virtual bool ApplyNumericControl(byte controlId, float delta)
        {
            return false;
        }

        protected virtual bool ApplyActionControl(byte controlId, int value)
        {
            return false;
        }

        [Server]
        protected void RefreshAllViewers()
        {
            if (_viewers.Count == 0)
            {
                return;
            }

            foreach (NetworkConnection viewer in _viewers)
            {
                if (viewer.IsValid)
                {
                    SendRefreshToViewer(viewer);
                }
            }
        }

        [Server]
        protected virtual void OnInterfaceTick()
        {
            if (_viewers.Count == 0)
            {
                return;
            }

            RefreshAllViewers();
        }

        protected override void OnDestroyed()
        {
            if (IsServerInitialized && ServerManager != null)
            {
                ServerManager.OnRemoteConnectionState -= HandleRemoteConnectionState;
            }

            ReleaseTickSubscription();
            base.OnDestroyed();
        }

        [Server]
        protected void OpenInterfaceForViewer(NetworkConnection conn)
        {
            if (_viewers.Add(conn) && IsConsole)
            {
                ConsoleAudio.ServerPlay(ConsoleAudio.TerminalOn, transform.position);
            }

            EnsureTickSubscription();
            SendOpenToViewer(conn);
        }

        protected abstract void SendOpenToViewer(NetworkConnection conn);

        protected abstract void SendRefreshToViewer(NetworkConnection conn);

        protected void DispatchClientOpen<TSnapshot>(NetworkConnection target, TSnapshot snapshot)
            where TSnapshot : struct
        {
            if (!ShouldApplyTargetedUi(target))
            {
                return;
            }

            if (!SubSystems.TryGet(out MachineInterfaceSubSystem subsystem))
            {
                return;
            }

            MachineInterfaceNetworkRegistry.DispatchOpen(subsystem, snapshot, this);
        }

        protected void DispatchClientRefresh<TSnapshot>(NetworkConnection target, TSnapshot snapshot)
            where TSnapshot : struct
        {
            if (!ShouldApplyTargetedUi(target))
            {
                return;
            }

            if (!SubSystems.TryGet(out MachineInterfaceSubSystem subsystem))
            {
                return;
            }

            MachineInterfaceNetworkRegistry.DispatchRefresh(subsystem, snapshot);
        }

        /// <summary>
        /// <c>TargetRpc(RunLocally = true)</c> also executes on the listen-server when sending to a
        /// remote client. UI must only apply when the RPC targets this process's local client
        /// (host opening for themselves, or a pure client receiving their TargetRpc).
        /// </summary>
        protected static bool ShouldApplyTargetedUi(NetworkConnection target)
        {
            return target != null && target.IsValid && target.IsLocalClient;
        }

        protected static bool TryResolveViewerConnection(IInteractionSource source, out NetworkConnection conn)
        {
            conn = null;

            if (source is Hand hand && hand.HandsController != null && hand.HandsController.Owner.IsValid)
            {
                conn = hand.HandsController.Owner;
                return true;
            }

            if (source is not Component component)
            {
                return false;
            }

            Hands hands = component.GetComponentInParent<Hands>();
            if (hands != null && hands.Owner.IsValid)
            {
                conn = hands.Owner;
                return true;
            }

            InteractionController interactionController = component.GetComponentInParent<InteractionController>();
            if (interactionController != null && interactionController.Owner.IsValid)
            {
                conn = interactionController.Owner;
                return true;
            }

            Transform current = component.transform;
            while (current != null)
            {
                if (current.TryGetComponent(out NetworkObject networkObject) && networkObject.Owner.IsValid)
                {
                    conn = networkObject.Owner;
                    return true;
                }

                current = current.parent;
            }

            return false;
        }

        private void HandleRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState != RemoteConnectionState.Stopped)
            {
                return;
            }

            if (_viewers.Remove(conn) && _viewers.Count == 0)
            {
                ReleaseTickSubscription();
            }
        }

        [TargetRpc(RunLocally = true)]
        private void TargetCloseInterface(NetworkConnection conn)
        {
            if (!ShouldApplyTargetedUi(conn))
            {
                return;
            }

            if (!SubSystems.TryGet(out MachineInterfaceSubSystem subsystem))
            {
                return;
            }

            subsystem.CloseFromNetwork(this);
        }

        private bool ValidateViewer(NetworkConnection conn, InteractionEvent interactionEvent)
        {
            if (conn == null || !conn.IsValid)
            {
                return false;
            }

            return InteractionExtensions.RangeCheck(interactionEvent);
        }

        private void EnsureTickSubscription()
        {
            if (!IsServerInitialized || _viewers.Count != 1)
            {
                return;
            }

            if (SubSystems.TryGet(out global::SS3D.Systems.Electricity.ElectricitySubSystem electricitySubSystem))
            {
                electricitySubSystem.OnTick += OnInterfaceTick;
            }
        }

        private void ReleaseTickSubscription()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (SubSystems.TryGet(out global::SS3D.Systems.Electricity.ElectricitySubSystem electricitySubSystem))
            {
                electricitySubSystem.OnTick -= OnInterfaceTick;
            }
        }
    }
}
