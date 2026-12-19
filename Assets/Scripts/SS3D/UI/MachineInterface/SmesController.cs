using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Electricity;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Networked SMES machine interface controller. Reads battery/circuit state and exposes input/output controls.
    /// </summary>
    [RequireComponent(typeof(SmesBattery))]
    [RequireComponent(typeof(AuthLogDeviceBehaviour))]
    public sealed partial class SmesController : AccessGatedMachineInterfaceBehaviour
    {
        private const float CriticalChargeThreshold = 0.05f;
        internal const float MinRateKw = 0f;
        internal const float MaxRateKw = 200f;

        // /tg/ SMES: input and output both start at 50 kW and go to 200.
        private const float DefaultRateKw = 50f;
        private const float RateStepKw = 1f;

        [SerializeField]
        private string _title = "SMES · ENERGY STORAGE";

        [SerializeField]
        [Tooltip("Device kind shown after the room name, e.g. \"Engineering — Substation Storage Bank\".")]
        private string _deviceKind = SmesInterfaceViewModel.DefaultDeviceKind;

        private readonly SyncVar<bool> _inputEnabled = new(true);

        private readonly SyncVar<bool> _outputEnabled = new(true);

        private readonly SyncVar<float> _inputMaxKw = new(DefaultRateKw);

        private readonly SyncVar<float> _outputMaxKw = new(DefaultRateKw);

        private SmesBattery _battery;

        protected override void OnAwake()
        {
            base.OnAwake();
            _inputEnabled.OnChange += OnBoolControlChanged;
            _outputEnabled.OnChange += OnBoolControlChanged;
            _inputMaxKw.OnChange += OnFloatControlChanged;
            _outputMaxKw.OnChange += OnFloatControlChanged;
        }

        public override string InterfaceId => MachineInterfaceIds.Smes;

        protected override byte ReadIdControlId => MachineInterfaceControlIds.Smes.ReadId;

        /// <summary>
        /// An SMES powers its own panel from its charge, or from a producer on its circuit, whether or not its input is on:
        /// a drained unit with the input switched off can still be switched back on once a generator runs.
        /// </summary>
        public override bool ScreenPowered
        {
            get
            {
                SmesBattery battery = _battery != null ? _battery : GetComponent<SmesBattery>();
                if (battery == null || battery.StoredEnergyKwh > 0f)
                {
                    return true;
                }

                return SubSystems.TryGet(out ElectricitySubSystem electricitySystem)
                    && electricitySystem.TryGetCircuitStats(battery, battery, out CircuitStats stats)
                    && stats.TotalSupplyKw > 0f;
            }
        }

        public override void OnStartServer()
        {
            _battery = GetComponent<SmesBattery>();
            base.OnStartServer();
            _battery.PartsRefreshed += HandlePartsRefreshed;
            ApplyOutputEnabled(_outputEnabled.Value);
            HandlePartsRefreshed();
        }

        public override void OnStopServer()
        {
            if (_battery != null)
            {
                _battery.PartsRefreshed -= HandlePartsRefreshed;
            }

            base.OnStopServer();
        }

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            TargetOpenInterface(conn, BuildSnapshot());
        }

        protected override void SendRefreshToViewer(NetworkConnection conn)
        {
            TargetRefreshInterface(conn, BuildSnapshot());
        }

        protected override bool ApplyControl(byte controlId, bool value)
        {
            if (!AccessGranted)
            {
                return false;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Smes.Input:
                {
                    _inputEnabled.Value = value;
                    return true;
                }

                case MachineInterfaceControlIds.Smes.Output:
                {
                    _outputEnabled.Value = value;
                    ApplyOutputEnabled(value);
                    return true;
                }

                default:
                {
                    return false;
                }
            }
        }

        protected override bool ApplyNumericControl(byte controlId, float delta)
        {
            if (!AccessGranted)
            {
                return false;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Smes.Input:
                {
                    _inputMaxKw.Value = Mathf.Clamp(_inputMaxKw.Value + delta, MinRateKw, MaxRateKw);
                    return true;
                }

                case MachineInterfaceControlIds.Smes.Output:
                {
                    _outputMaxKw.Value = Mathf.Clamp(_outputMaxKw.Value + delta, MinRateKw, MaxRateKw);
                    return true;
                }

                default:
                {
                    return false;
                }
            }
        }

        private static SmesPowerState DerivePowerState(float chargePct, CircuitStats stats, bool inputActive, bool outputActive)
        {
            if (chargePct <= CriticalChargeThreshold && !inputActive)
            {
                return SmesPowerState.Fault;
            }

            if (!inputActive && outputActive)
            {
                return SmesPowerState.Degraded;
            }

            if (stats.TotalDemandKw > stats.TotalSupplyKw + 0.01f && outputActive)
            {
                return SmesPowerState.Overload;
            }

            return SmesPowerState.Nominal;
        }

        private static SmesChargeTrend DeriveChargeTrend(SmesPowerState powerState, CircuitStats stats)
        {
            return powerState switch
            {
                SmesPowerState.Fault => SmesChargeTrend.Critical,
                SmesPowerState.Overload => SmesChargeTrend.DrainingFast,
                SmesPowerState.Degraded when stats.BatteryDraining => SmesChargeTrend.Draining,
                _ => SmesChargeTrend.Steady,
            };
        }

        private static string BuildConnectionStateText(SmesPowerState powerState, bool inputActive, bool outputActive)
        {
            return powerState switch
            {
                SmesPowerState.Fault => "Both links down — unit in protective shutdown.",
                SmesPowerState.Degraded => "Input link down — output still served from storage.",
                SmesPowerState.Overload => "Distribution grid drawing more than input supplies.",
                _ when inputActive && outputActive => "Grid link nominal — both connections healthy.",
                _ when inputActive => "Input connected — output idle.",
                _ when outputActive => "Output active — no upstream input detected.",
                _ => "Standing by.",
            };
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, SmesInterfaceSnapshot snapshot)
        {
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, SmesInterfaceSnapshot snapshot)
        {
            DispatchClientRefresh(conn, snapshot);
        }

        private SmesInterfaceSnapshot BuildSnapshot()
        {
            if (_battery == null)
            {
                _battery = GetComponent<SmesBattery>();
            }

            CircuitStats stats = default;
            if (SubSystems.TryGet(out ElectricitySubSystem electricitySubSystem) && _battery != null)
            {
                electricitySubSystem.TryGetCircuitStats(_battery, _battery, out stats);
            }

            float chargePct = _battery != null && _battery.MaxCapacityKwh > 0f
                ? _battery.StoredEnergyKwh / _battery.MaxCapacityKwh
                : 0f;

            int rateScale = _battery != null ? _battery.RateScale : 1;
            float inputKw = Mathf.Min(stats.TotalSupplyKw, _inputMaxKw.Value * rateScale);
            float outputKw = Mathf.Min(stats.TotalDemandKw, _outputMaxKw.Value * rateScale);
            bool inputActive = _inputEnabled.Value && stats.TotalSupplyKw > 0f;
            bool outputActive = _outputEnabled.Value && _battery is { IsOn: true } && outputKw > 0f;

            SmesPowerState powerState = DerivePowerState(chargePct, stats, inputActive, outputActive);
            SmesChargeTrend chargeTrend = DeriveChargeTrend(powerState, stats);

            SmesInterfaceSnapshot snapshot = new()
            {
                MachineObjectId = NetworkObject.ObjectId,
                InterfaceId = InterfaceId,
                Title = _title,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, _deviceKind),
                PowerState = (byte)powerState,
                ChargePct = chargePct,
                ChargeTrend = (byte)chargeTrend,
                InputCurrentKw = inputActive ? inputKw : 0f,
                OutputCurrentKw = outputActive ? outputKw : 0f,
                InputMaxKw = _inputMaxKw.Value,
                OutputMaxKw = _outputMaxKw.Value,
                InputEnabled = _inputEnabled.Value,
                OutputEnabled = _outputEnabled.Value,
                InputActive = inputActive,
                OutputActive = outputActive,
                ConnectionStateText = BuildConnectionStateText(powerState, inputActive, outputActive),
                AccessGranted = AccessGranted,
                AccessScanning = AccessScanning,
                AccessDenied = AccessDenied,
            };

            return snapshot;
        }

        private void OnBoolControlChanged(bool oldValue, bool newValue, bool asServer)
        {
            if (!asServer)
            {
                return;
            }

            if (_battery != null)
            {
                ApplyOutputEnabled(_outputEnabled.Value);
                ApplyRates();
            }

            RefreshAllViewers();
        }

        private void OnFloatControlChanged(float oldValue, float newValue, bool asServer)
        {
            if (!asServer)
            {
                return;
            }

            ApplyRates();
            RefreshAllViewers();
        }

        private void ApplyOutputEnabled(bool enabled)
        {
            if (_battery != null)
            {
                _battery.IsOn = enabled;
            }
        }

        /// <summary>
        /// Server: its parts changed. A setup restored before its cells arrived sets their charge now, once (see
        /// <c>SmesController.Setup</c>); then the limits are applied again.
        /// </summary>
        private void HandlePartsRefreshed()
        {
            SmesBattery battery = Battery;
            if (battery != null && battery.HasAllCells && _chargePercentOnCells >= 0)
            {
                battery.StoredEnergyKwh = battery.MaxCapacityKwh * _chargePercentOnCells / FullPercent;
                _chargePercentOnCells = -1;
            }

            ApplyRates();
        }

        /// <summary>
        /// Server: the panel is the only writer of the battery's limits: its input and output rates times the capacitor's
        /// grade (/tg/ <c>RefreshParts</c>), and no charging with the input off. Runs again on every part change, so a swap
        /// or a load keeps the panel's settings.
        /// </summary>
        private void ApplyRates()
        {
            SmesBattery battery = Battery;
            if (battery == null)
            {
                return;
            }

            int scale = battery.RateScale;
            battery.Init(_outputMaxKw.Value * scale, battery.MaxCapacityKwh, battery.StoredEnergyKwh,
                _inputEnabled.Value ? _inputMaxKw.Value * scale : 0f);
        }
    }
}
