using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Computers;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.UI.MachineInterface;
using UnityEngine;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// Shows a <see cref="ComputerDevice"/>'s screen in the machine window. Who may work it is the kind of device's to say
    /// (<see cref="MayUse"/>), checked on every request and every tick. It sends the screen only when something on it changed.
    /// </summary>
    [RequireComponent(typeof(ComputerDevice))]
    public abstract class ComputerInterfaceBehaviour : MachineInterfaceBehaviour, IComputerBridge
    {
        /// <summary>Requests a second from one client; more are dropped.</summary>
        private const int RequestsPerSecond = 20;

        private readonly RequestLimiter _requests = new(RequestsPerSecond);

        [SerializeField]
        [Tooltip("On the window's frame.")]
        private string _modelLabel = "PDA";

        private ComputerDevice _device;
        private bool _changed;
        private bool _starting;
        private bool _hadSignal;

        public override string InterfaceId => ComputerUi.InterfaceId;

        /// <summary>Someone's own notes and messages.</summary>
        public override bool GhostsMayView => false;

        /// <summary>Dark without power.</summary>
        public override bool ScreenPowered => Device.IsOn;

        /// <summary>Client: this device's window is the one open.</summary>
        public bool IsScreenOpen => SubSystems.TryGet(out MachineInterfaceSubSystem windows) && windows.IsOpenFor(this);

        protected ComputerDevice Device => _device != null ? _device : _device = GetComponent<ComputerDevice>();

        public override void OnStartServer()
        {
            base.OnStartServer();
            Device.Changed += HandleDeviceChanged;
            Device.ShutDown += HandleShutDown;
        }

        public override void OnStopServer()
        {
            Device.Changed -= HandleDeviceChanged;
            Device.ShutDown -= HandleShutDown;
            base.OnStopServer();
        }

        public void OpenApp(string id) => CmdOpenApp(id);

        public void Input(string app, byte action, int value, string text) => CmdInput(app, action, value, text);

        /// <summary>Server: whether <paramref name="hand"/>, the acting one of a client's own body, can work the device now.</summary>
        protected abstract bool MayUse(HumanInventory inventory, Hand hand);

        /// <summary>Server: someone did something on the screen.</summary>
        protected virtual void OnRequest()
        {
        }

        /// <summary>Server: turns the device on for someone opening it, who then sees it start.</summary>
        protected void ServerWake()
        {
            if (this.RefuseOnClient()) return;
            _starting = !Device.IsOn && Device.ServerTurnOn();
        }

        /// <summary>Server: whether the client's own body can act and may use the device.</summary>
        protected bool IsOn(NetworkConnection conn, out Hand hand)
        {
            hand = null;
            if (!SubSystems.TryGet(out EntitySubSystem entities)
                || !entities.TryGetOwnedEntity(conn, out Entity body)
                || !body.TryGetComponent(out HumanInventory inventory)
                || inventory.Hands == null)
            {
                return false;
            }

            hand = inventory.Hands.SelectedHand;
            return hand != null && hand.CanActNow() && MayUse(inventory, hand);
        }

        protected bool Accepts(NetworkConnection sender) =>
            sender != null && sender.IsValid && _requests.TryTake(sender.ClientId, Time.unscaledTimeAsDouble);

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            TargetOpen(conn, Snapshot());
            _starting = false;
        }

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefresh(conn, Snapshot());

        // The screen's own requests carry text and an app's name, which the shared controls can't.
        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override void OnInterfaceTick()
        {
            if (this.RefuseOnClient()) return;
            foreach (NetworkConnection viewer in Viewers.ToArray())
            {
                if (!IsOn(viewer, out _))
                {
                    ServerCloseForViewer(viewer);
                }
            }

            _changed |= Device.HasSignal != _hadSignal;
            SendChanges();
        }

        [AuthorityCheck(AuthorityKind.Revalidated, "a viewer whose own body may still use the device; the device checks the app and its access")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdOpenApp(string id, NetworkConnection sender = null)
        {
            if (!Accepts(sender) || !Viewers.Contains(sender) || IsViewOnly(sender) || !IsOn(sender, out Hand hand))
            {
                return;
            }

            OnRequest();
            if (string.IsNullOrEmpty(id))
            {
                Device.ServerGoHome();
            }
            else if (!Device.ServerOpenApp(id) && Device.IsOn && Device.Storage.Has(id)
                && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(ActionMessageKeys.DeviceAccessDenied, hand.HandsController.NetworkObject, null, NetworkObject);
            }

            SendChanges();
        }

        [AuthorityCheck(AuthorityKind.Revalidated, "a viewer whose own body may still use the device; the app checks what it is given")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdInput(string app, byte action, int value, string text, NetworkConnection sender = null)
        {
            if (!Accepts(sender) || !Viewers.Contains(sender) || IsViewOnly(sender) || !IsOn(sender, out Hand hand))
            {
                return;
            }

            OnRequest();
            Device.ServerInput(app, new ComputerInput(action, value, text, sender, hand));
            SendChanges();
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpen(NetworkConnection conn, ComputerSnapshot snapshot)
        {
            snapshot.Bridge = this;
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefresh(NetworkConnection conn, ComputerSnapshot snapshot)
        {
            // Another device's window may have taken this one's place.
            if (IsScreenOpen)
            {
                snapshot.Bridge = this;
                DispatchClientRefresh(conn, snapshot);
            }
        }

        private ComputerSnapshot Snapshot()
        {
            ComputerSnapshot snapshot = ComputerSnapshots.Of(Device, InterfaceId, _modelLabel, _starting);
            _hadSignal = snapshot.HasSignal;
            return snapshot;
        }

        private void HandleDeviceChanged() => _changed = true;

        private void HandleShutDown()
        {
            foreach (NetworkConnection viewer in Viewers.ToArray())
            {
                ServerCloseForViewer(viewer);
            }
        }

        private void SendChanges()
        {
            if (_changed)
            {
                _changed = false;
                RefreshAllViewers();
            }
        }
    }
}
