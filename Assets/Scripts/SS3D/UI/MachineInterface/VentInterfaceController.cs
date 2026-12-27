using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Electricity;
using UnityEngine;
using UnityEngine.Serialization;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Networked vent machine interface.
    /// </summary>
    [RequireComponent(typeof(VentController))]
    public sealed class VentInterfaceController : AtmosMachineInterfaceBehaviour
    {
        [SerializeField]
        private string _title = "VENT · ATMOSPHERICS";

        [SerializeField]
        private string _modelLabel = "VT-14 · atmospheric vent unit";

        [SerializeField]
        private string _deviceTitle = "VT-14";

        [SerializeField]
        [Tooltip("Device kind shown after the room name, e.g. \"Medbay — Atmospheric Vent\".")]
        [FormerlySerializedAs("_subtitle")]
        private string _deviceKind = "Atmospheric Vent";

        [SerializeField]
        private BasicPowerConsumer _powerConsumer;

        private VentController _vent;

        public int TargetPressureKpa => _vent != null ? _vent.TargetPressureKpa : 101;

        public override string InterfaceId => MachineInterfaceIds.Vent;

        public override void OnStartServer()
        {
            _vent = GetComponent<VentController>();
            if (_powerConsumer == null)
            {
                TryGetComponent(out _powerConsumer);
            }

            base.OnStartServer();
        }

        protected override bool ApplyControl(byte controlId, bool value)
        {
            if (!AccessGranted)
            {
                return false;
            }

            if (_vent == null)
            {
                _vent = GetComponent<VentController>();
            }

            if (_vent == null)
            {
                return false;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Atmos.Power:
                    _vent.ServerSetEnabled(value);
                    break;
                case MachineInterfaceControlIds.Atmos.ChecksRoom:
                    _vent.ServerSetChecks(value, _vent.ChecksLine);
                    break;
                case MachineInterfaceControlIds.Atmos.ChecksLine:
                    _vent.ServerSetChecks(_vent.ChecksRoom, value);
                    break;
                case MachineInterfaceControlIds.Atmos.Overclock:
                    _vent.ServerSetOverclocked(value);
                    break;
                default:
                    return false;
            }

            RefreshAllViewers();
            return true;
        }

        protected override bool ApplyNumericControl(byte controlId, float delta)
        {
            if (!AccessGranted)
            {
                return false;
            }

            if (_vent == null)
            {
                _vent = GetComponent<VentController>();
            }

            if (_vent == null)
            {
                return false;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Atmos.TargetPressure:
                    _vent.ServerSetTargetPressureKpa(VentController.StepPressureKpa(_vent.TargetPressureKpa, delta));
                    break;
                case MachineInterfaceControlIds.Atmos.LineMinimum:
                    _vent.ServerSetLineMinimumKpa(VentController.StepPressureKpa(_vent.LineMinimumKpa, delta));
                    break;
                default:
                    return false;
            }

            RefreshAllViewers();
            return true;
        }

        /// <summary>A typed pressure comes as an action carrying the number; the vent's setters clamp it.</summary>
        protected override bool ApplyActionControl(byte controlId, int value)
        {
            if (controlId == MachineInterfaceControlIds.Atmos.ReadId)
            {
                return base.ApplyActionControl(controlId, value);
            }

            if (!AccessGranted || _vent == null)
            {
                return false;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Atmos.TargetPressure:
                    _vent.ServerSetTargetPressureKpa(value);
                    break;
                case MachineInterfaceControlIds.Atmos.LineMinimum:
                    _vent.ServerSetLineMinimumKpa(value);
                    break;
                default:
                    return false;
            }

            RefreshAllViewers();
            return true;
        }

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            TargetOpenInterface(conn, BuildSnapshot());
        }

        protected override void SendRefreshToViewer(NetworkConnection conn)
        {
            TargetRefreshInterface(conn, BuildSnapshot());
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, VentInterfaceSnapshot snapshot)
        {
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, VentInterfaceSnapshot snapshot)
        {
            DispatchClientRefresh(conn, snapshot);
        }

        private VentInterfaceSnapshot BuildSnapshot()
        {
            if (_vent == null)
            {
                _vent = GetComponent<VentController>();
            }

            bool powerOk = PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Allow);
            bool powered = _vent != null && _vent.IsEnabled;
            bool connected = _vent != null && _vent.TryGetConnectedNetwork(out _);
            bool flowing = _vent != null && _vent.IsPortFlowing;

            float roomPressure = 0f;
            float linePressure = 0f;
            _vent?.GetPressures(out roomPressure, out linePressure);

            VentScenario scenario;
            if (!powerOk || (_vent != null && _vent.IsBroken))
            {
                scenario = VentScenario.Fault;
            }
            else if (!powered)
            {
                scenario = VentScenario.Idle;
            }
            else if (flowing)
            {
                scenario = VentScenario.Pressurizing;
            }
            else
            {
                scenario = VentScenario.Idle;
            }

            return new VentInterfaceSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                Title = _title,
                ModelLabel = _modelLabel,
                DeviceTitle = _deviceTitle,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, _deviceKind),
                PowerOk = powerOk,
                Powered = powered,
                Connected = connected,
                Scenario = (byte)scenario,
                AccessGranted = AccessGranted,
                AccessScanning = AccessScanning,
                AccessDenied = AccessDenied,
                TargetPressureKpa = TargetPressureKpa,
                RoomPressureKpa = roomPressure,
                LinePressureKpa = linePressure,
                ChecksRoom = _vent == null || _vent.ChecksRoom,
                ChecksLine = _vent != null && _vent.ChecksLine,
                LineMinimumKpa = _vent != null ? _vent.LineMinimumKpa : 0,
                Overclocked = _vent != null && _vent.IsOverclocked,
                FanWearPercent = _vent != null ? _vent.FanWearPercent : 0,
                FanBroken = _vent != null && _vent.IsBroken,
            };
        }
    }
}
