using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Electricity;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// A freezer's or heater's panel, on the pump's (<see cref="PumpRegulation.Temperature"/>): power, and the target
    /// temperature in 10 K steps between /tg/'s 73.15 and 573.15 K, against the line's own temperature. Unlike the pump's,
    /// it has no ID gate: anyone who can reach one can set it, as /tg/'s thermomachine has no req_access. The panel always
    /// reports access granted, so the pump layout shows its controls unlocked, and the ID reader does nothing.
    /// </summary>
    public sealed class ThermomachineInterfaceController : AtmosMachineInterfaceBehaviour
    {
        private AtmosThermomachineController _machine;
        private BasicPowerConsumer _powerConsumer;

        private AtmosThermomachineController Machine =>
            _machine != null ? _machine : _machine = GetComponent<AtmosThermomachineController>();

        public override string InterfaceId => MachineInterfaceIds.Pump;

        public override void OnStartServer()
        {
            TryGetComponent(out _powerConsumer);
            base.OnStartServer();
        }

        protected override bool ApplyActionControl(byte controlId, int value) => controlId == ReadIdControlId;

        protected override bool ApplyControl(byte controlId, bool value)
        {
            if (controlId != MachineInterfaceControlIds.Atmos.Power || Machine == null)
                return false;

            Machine.ServerSetEnabled(value);
            RefreshAllViewers();
            return true;
        }

        protected override bool ApplyNumericControl(byte controlId, float delta)
        {
            if (controlId != MachineInterfaceControlIds.Atmos.TargetPressure || Machine == null)
                return false;

            // The pump's stepper sends a hundredth of a kPa step; here ten of those are a kelvin, as the client predicts.
            int step = Mathf.RoundToInt(delta * 100f) / 10;
            Machine.ServerSetTargetTemperature(Machine.TargetTemperature + step);
            RefreshAllViewers();
            return true;
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, PumpInterfaceSnapshot snapshot) => DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, PumpInterfaceSnapshot snapshot) => DispatchClientRefresh(conn, snapshot);

        private PumpInterfaceSnapshot BuildSnapshot()
        {
            bool connected = Machine != null && Machine.TryGetConnectedNetwork(out _);
            bool working = Machine != null && Machine.IsPortFlowing;
            string title = name.Contains("Heater") ? "Heater" : "Freezer";
            return new PumpInterfaceSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                Title = title.ToUpperInvariant() + " · ATMOSPHERICS",
                ModelLabel = "Thermomachine",
                DeviceTitle = title,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, title),
                PowerOk = PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Allow),
                Powered = Machine != null && Machine.IsEnabled,
                Connected = connected,
                Scenario = (byte)(working ? PumpScenario.Pumping : PumpScenario.Idle),
                AccessGranted = true,
                AccessScanning = false,
                AccessDenied = false,
                Regulation = (byte)PumpRegulation.Temperature,
                TargetOutletPressureKpa = Machine != null ? Mathf.RoundToInt(Machine.TargetTemperature) : 0,
                InletPressureKpa = Machine != null ? Machine.LastNetworkTemperature : 0f,
            };
        }
    }
}
