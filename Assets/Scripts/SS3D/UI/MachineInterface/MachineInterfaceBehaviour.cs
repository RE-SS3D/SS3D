using FishNet.Connection;
using FishNet.Managing.Server;
using FishNet.Object;
using FishNet.Transporting;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Entities;
using SS3D.Systems.Tile.MapEditor;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    public abstract class MachineInterfaceBehaviour : InteractionTargetNetworkBehaviour, IMachineInterfaceProvider, IMachineInterfaceClientBridge, IUseTarget,
        IGhostViewable
    {
        /// <summary>The most a typed control may carry.</summary>
        private const int MaxControlText = 128;

        private readonly HashSet<NetworkConnection> _viewers = new();
        private ElectricitySubSystem _tickSource;

        // Server: viewers who opened the screen as ghosts (observer.md §3); of those, the ones who may only look, and the
        // admin ghosts with Admin Interact on, who also skip the lock (/tg/ HAS_SILICON_ACCESS).
        private readonly HashSet<NetworkConnection> _ghostViewers = new();
        private readonly HashSet<NetworkConnection> _readOnlyViewers = new();
        private readonly HashSet<NetworkConnection> _lockBypassViewers = new();

        public abstract string InterfaceId { get; }

        protected NetworkConnection LastControlConnection { get; private set; }

        /// <summary>
        /// Server: the viewer the current work is for: the one pressing a control while it applies, and the one a screen is
        /// being built for while it is sent. What one viewer is shown can differ from another's (an admin ghost sees the
        /// lock open); null outside both.
        /// </summary>
        protected NetworkConnection ActingViewer { get; private set; }

        /// <summary>
        /// Whether a ghost may open this screen by clicking it (<see cref="IGhostViewable"/>). Default: yes, a machine's
        /// own screen. A handheld's screen or a panel only a hand on the wires can work says no.
        /// </summary>
        public virtual bool GhostsMayView => true;

        NetworkObject IMachineInterfaceProvider.NetworkObject => NetworkObject;

        /// <summary>
        /// A console: /tg/'s terminal sounds play as its screen opens and closes and as its buttons are pressed
        /// (<see cref="ConsoleAudio"/>). Off for machine panels such as vents, APCs and vendors, and for an unpowered
        /// console.
        /// </summary>
        protected virtual bool IsConsole => false;

        /// <summary>
        /// Whether the panel's screen is on (electricity.md §4). Without power it goes dark and takes no input; only close
        /// works. Default: a machine that draws power needs it, and one that draws none (a canister, a meter) is always on.
        /// Read on the server, which tells each viewer.
        /// </summary>
        public virtual bool ScreenPowered
        {
            get
            {
                TryGetComponent(out IPowerConsumer consumer);
                return PowerGate.IsPowered(consumer, NullConsumerPolicy.Allow);
            }
        }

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

        /// <summary>Sends a control with something typed, for a panel that takes it (<see cref="ApplyTextControl"/>).</summary>
        public void SetTextControl(byte controlId, int value, string text)
        {
            CmdSetTextControl(controlId, value, text);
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

            // No close RPC here: the object is already deinitializing, so FishNet drops it. Each client closes its own
            // panel in OnStopClient instead.
            _viewers.Clear();
            _ghostViewers.Clear();
            _readOnlyViewers.Clear();
            _lockBypassViewers.Clear();
            ReleaseTickSubscription();
            base.OnStopServer();
        }

        public void ServerHandleOpenRequest(InteractionEvent interactionEvent)
        {
            if (this.RefuseOnClient()) return;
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

            ForgetViewerMode(conn);
            OpenInterfaceForViewer(conn);
        }

        /// <summary>
        /// Server: a ghost clicked this machine (<see cref="GhostMachineViewer"/> checked the range and the role). No range
        /// or <see cref="ServerAllowOpen"/> here: a ghost doesn't reach, and nothing shocks it. The screen takes no input
        /// from it unless <paramref name="interactive"/>.
        /// </summary>
        public void ServerOpenForGhost(NetworkConnection conn, bool interactive)
        {
            if (!IsServerInitialized || conn == null || !conn.IsValid || !GhostsMayView)
            {
                return;
            }

            _ghostViewers.Add(conn);
            if (interactive)
            {
                _readOnlyViewers.Remove(conn);
                _lockBypassViewers.Add(conn);
            }
            else
            {
                _readOnlyViewers.Add(conn);
                _lockBypassViewers.Remove(conn);
            }

            OpenInterfaceForViewer(conn);
            TargetSetReadOnly(conn, !interactive);
        }

        /// <summary>Server: the ghost flew out of range; a body's screen is not this call's to close.</summary>
        public void ServerCloseForGhost(NetworkConnection conn)
        {
            if (IsServerInitialized && conn != null && _ghostViewers.Contains(conn))
            {
                ServerCloseForViewer(conn);
            }
        }

        /// <summary>Server: the viewer opened the screen as a ghost, so walking off or losing a body does not close it.</summary>
        protected bool IsGhostViewer(NetworkConnection conn) => conn != null && _ghostViewers.Contains(conn);

        /// <summary>Server: the viewer is an admin ghost with Admin Interact on: the machine's lock does not stop them.</summary>
        protected bool ViewerBypassesLocks(NetworkConnection conn) => conn != null && _lockBypassViewers.Contains(conn);

        /// <summary>Server: handcuffs went on the viewer, or someone took hold of them, after the screen was opened: they can read it, not work it.</summary>
        private bool IsCuffedBody(NetworkConnection conn) => !IsGhostViewer(conn)
            && SubSystems.TryGet(out EntitySubSystem entities) && entities.TryGetOwnedEntity(conn, out Entity entity) && BodyGrab.HandsBound(entity);

        [AuthorityCheck(AuthorityKind.Viewer)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdSetControl(byte controlId, bool value, NetworkConnection conn = null)
        {
            if (conn == null || !conn.IsValid || !_viewers.Contains(conn) || _readOnlyViewers.Contains(conn) || IsCuffedBody(conn) || !ScreenPowered)
            {
                return;
            }

            LastControlConnection = conn;
            ActingViewer = conn;
            MapEditorSetupTracker.Track(conn, () => ApplyControl(controlId, value), gameObject);
            LastControlConnection = null;
            ActingViewer = null;
            RecordAdminControl(conn, controlId, value);
            PlayKeyPress();
        }

        [AuthorityCheck(AuthorityKind.Viewer)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdSetNumericControl(byte controlId, float delta, NetworkConnection conn = null)
        {
            if (conn == null || !conn.IsValid || !_viewers.Contains(conn) || _readOnlyViewers.Contains(conn) || IsCuffedBody(conn) || !RpcInput.IsFinite(delta) || !ScreenPowered)
            {
                return;
            }

            LastControlConnection = conn;
            ActingViewer = conn;
            MapEditorSetupTracker.Track(conn, () => ApplyNumericControl(controlId, delta), gameObject);
            LastControlConnection = null;
            ActingViewer = null;
            RecordAdminControl(conn, controlId, delta);
            PlayKeyPress();
        }

        [AuthorityCheck(AuthorityKind.Viewer)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdSetActionControl(byte controlId, int value, NetworkConnection conn = null)
        {
            if (conn == null || !conn.IsValid || !_viewers.Contains(conn) || _readOnlyViewers.Contains(conn) || IsCuffedBody(conn) || !ScreenPowered)
            {
                return;
            }

            LastControlConnection = conn;
            ActingViewer = conn;
            MapEditorSetupTracker.Track(conn, () => ApplyActionControl(controlId, value), gameObject);
            LastControlConnection = null;
            ActingViewer = null;
            RecordAdminControl(conn, controlId, value);
            PlayKeyPress();
        }

        [AuthorityCheck(AuthorityKind.Viewer)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdSetTextControl(byte controlId, int value, string text, NetworkConnection conn = null)
        {
            if (conn == null || !conn.IsValid || !_viewers.Contains(conn) || _readOnlyViewers.Contains(conn) || IsCuffedBody(conn)
                || text == null || text.Length > MaxControlText || !ScreenPowered)
            {
                return;
            }

            LastControlConnection = conn;
            ActingViewer = conn;
            MapEditorSetupTracker.Track(conn, () => ApplyTextControl(controlId, value, text), gameObject);
            LastControlConnection = null;
            ActingViewer = null;
            RecordAdminControl(conn, controlId, value);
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

            if (_viewers.Remove(conn))
            {
                ForgetViewerMode(conn);
                OnViewerRemoved(conn);
                if (IsConsole)
                {
                    ConsoleAudio.ServerPlay(ConsoleAudio.TerminalOff, transform.position);
                }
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
        protected virtual bool ServerAllowOpen(InteractionEvent interactionEvent)
        {
            if (this.RefuseOnClient()) return false;
            return true;
        }

        /// <summary>
        /// Server: a viewer's screen has gone (they closed it, the machine did, or they disconnected), so what was kept
        /// for them ends here. Default: nothing kept.
        /// </summary>
        protected virtual void OnViewerRemoved(NetworkConnection conn)
        {
        }

        /// <summary>The connections with this interface open, for per-viewer checks (range, tool in hand).</summary>
        protected IReadOnlyCollection<NetworkConnection> Viewers => _viewers;

        /// <summary>Server: whether a viewer can only look at the screen.</summary>
        protected bool IsViewOnly(NetworkConnection conn) => _readOnlyViewers.Contains(conn);

        /// <summary>Server: lets a viewer only look at the screen, or work it again.</summary>
        protected void ServerSetViewOnly(NetworkConnection conn, bool viewOnly)
        {
            if (this.RefuseOnClient()) return;
            if (!_viewers.Contains(conn))
            {
                return;
            }

            if (viewOnly)
            {
                _readOnlyViewers.Add(conn);
            }
            else
            {
                _readOnlyViewers.Remove(conn);
            }

            TargetSetReadOnly(conn, viewOnly);
        }

        /// <summary>Server: closes the interface for one viewer, as if they had pressed close.</summary>
        protected void ServerCloseForViewer(NetworkConnection conn)
        {
            if (this.RefuseOnClient()) return;
            if (conn == null || !_viewers.Remove(conn))
            {
                return;
            }

            ForgetViewerMode(conn);
            OnViewerRemoved(conn);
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

        /// <summary>Server: a control that came with something typed, at most <see cref="MaxControlText"/> long and otherwise unchecked.</summary>
        protected virtual bool ApplyTextControl(byte controlId, int value, string text)
        {
            if (this.RefuseOnClient()) return false;
            return false;
        }

        protected void RefreshAllViewers()
        {
            if (this.RefuseOnClient()) return;
            if (_viewers.Count == 0)
            {
                return;
            }

            bool powered = ScreenPowered;
            foreach (NetworkConnection viewer in _viewers)
            {
                if (viewer.IsValid)
                {
                    NetworkConnection acting = ActingViewer;
                    ActingViewer = viewer;
                    try
                    {
                        SendRefreshToViewer(viewer);
                    }
                    finally
                    {
                        ActingViewer = acting;
                    }

                    TargetSetScreen(viewer, powered);
                }
            }
        }

        protected virtual void OnInterfaceTick()
        {
            if (this.RefuseOnClient()) return;
            if (_viewers.Count == 0)
            {
                return;
            }

            RefreshAllViewers();
        }

        /// <summary>The machine despawned or left this client's view: close its panel if it is the open one.</summary>
        public override void OnStopClient()
        {
            CloseLocalPanel();
            base.OnStopClient();
        }

        protected override void OnDestroyed()
        {
            CloseLocalPanel();
            if (IsServerInitialized && ServerManager != null)
            {
                ServerManager.OnRemoteConnectionState -= HandleRemoteConnectionState;
            }

            ReleaseTickSubscription();
            base.OnDestroyed();
        }

        private void CloseLocalPanel()
        {
            if (SubSystems.TryGet(out MachineInterfaceSubSystem subsystem))
            {
                subsystem.CloseFromNetwork(this);
            }
        }

        protected void OpenInterfaceForViewer(NetworkConnection conn)
        {
            if (this.RefuseOnClient()) return;
            if (_viewers.Add(conn) && IsConsole)
            {
                ConsoleAudio.ServerPlay(ConsoleAudio.TerminalOn, transform.position);
            }

            EnsureTickSubscription();
            NetworkConnection acting = ActingViewer;
            ActingViewer = conn;
            try
            {
                SendOpenToViewer(conn);
            }
            finally
            {
                ActingViewer = acting;
            }

            // After the open, on the same reliable channel: the panel exists by the time this arrives.
            TargetSetScreen(conn, ScreenPowered);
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

            if (_viewers.Remove(conn))
            {
                ForgetViewerMode(conn);
                OnViewerRemoved(conn);
                if (_viewers.Count == 0)
                {
                    ReleaseTickSubscription();
                }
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

        /// <summary>Server: a viewer's screen closed, so whether they came as a ghost goes with it.</summary>
        private void ForgetViewerMode(NetworkConnection conn)
        {
            _ghostViewers.Remove(conn);
            _readOnlyViewers.Remove(conn);
            _lockBypassViewers.Remove(conn);
        }

        /// <summary>Server: an admin ghost worked a control; the admin log keeps who did what to which machine.</summary>
        private void RecordAdminControl(NetworkConnection conn, byte controlId, object value)
        {
            if (ViewerBypassesLocks(conn))
            {
                GhostAdminInteract.ServerRecord(conn, $"object:{ObjectId}", name, "admin-interact-control",
                    $"set {InterfaceId} control {controlId} to {value}");
            }
        }

        /// <summary>The screen is this client's to look at only: the panel shows VIEW ONLY and sends no controls.</summary>
        [TargetRpc(RunLocally = true)]
        private void TargetSetReadOnly(NetworkConnection conn, bool readOnly)
        {
            if (!ShouldApplyTargetedUi(conn))
            {
                return;
            }

            if (!SubSystems.TryGet(out MachineInterfaceSubSystem subsystem))
            {
                return;
            }

            subsystem.SetReadOnlyFromNetwork(this, readOnly);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetSetScreen(NetworkConnection conn, bool powered)
        {
            if (!ShouldApplyTargetedUi(conn))
            {
                return;
            }

            if (!SubSystems.TryGet(out MachineInterfaceSubSystem subsystem))
            {
                return;
            }

            subsystem.SetScreenFromNetwork(this, powered);
        }

        private bool ValidateViewer(NetworkConnection conn, InteractionEvent interactionEvent)
        {
            if (conn == null || !conn.IsValid)
            {
                return false;
            }

            return InteractionExtensions.RangeCheck(interactionEvent);
        }

        /// <summary>
        /// One subscription per machine, however many times a viewer reopens it. Reopening used to subscribe again with
        /// the viewer count still at 1; the extra delegate outlived the machine and threw on every electricity tick,
        /// which skipped every subscriber after it (playtest 2026-12-19).
        /// </summary>
        private void EnsureTickSubscription()
        {
            if (_tickSource != null || !IsServerInitialized || _viewers.Count == 0)
            {
                return;
            }

            if (SubSystems.TryGet(out ElectricitySubSystem electricitySubSystem))
            {
                _tickSource = electricitySubSystem;
                _tickSource.OnTick += HandleElectricityTick;
            }
        }

        /// <summary>Not gated on IsServerInitialized: teardown can run after FishNet has deinitialized the object.</summary>
        private void ReleaseTickSubscription()
        {
            if (_tickSource == null)
            {
                return;
            }

            _tickSource.OnTick -= HandleElectricityTick;
            _tickSource = null;
        }

        private void HandleElectricityTick()
        {
            // A machine destroyed without its teardown running drops its own subscription instead of throwing.
            if (this == null || !IsServerInitialized)
            {
                ReleaseTickSubscription();
                return;
            }

            OnInterfaceTick();
        }
    }
}
