using System.Text;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Panel for a gas canister or large tank: tank pressure, contents, release pressure and the valve. Open to anyone,
    /// as /tg/'s canister UI is.
    /// </summary>
    [RequireComponent(typeof(GasCanister))]
    public sealed class CanisterInterfaceController : MachineInterfaceBehaviour
    {
        private static readonly GasPanelRow[] NoGases = new GasPanelRow[0];

        [SerializeField]
        private string _modelLabel = "PGC-90 · portable gas canister";

        [SerializeField]
        private string _deviceTitle = "PGC-90";

        [SerializeField]
        [Tooltip("Device kind shown after the room name, e.g. \"Atmospherics — Gas Canister\".")]
        private string _deviceKind = CanisterInterfaceViewModel.DefaultDeviceKind;

        private readonly StringBuilder _contents = new();
        private GasCanister _canister;

        private GasCanister Canister => _canister != null ? _canister : _canister = GetComponent<GasCanister>();

        public override string InterfaceId => MachineInterfaceIds.Canister;

        /// <summary>Under wrapping paper nothing on it can be worked, from a panel already open either.</summary>
        private bool Wrapped => TryGetComponent(out IObjectCover cover) && cover.Covering;

        protected override bool ApplyControl(byte controlId, bool value)
        {
            if (controlId != MachineInterfaceControlIds.Atmos.Power || Canister == null || Canister.IsBurst || Wrapped)
            {
                return false;
            }

            Canister.ServerSetValveOpen(value);
            RefreshAllViewers();
            return true;
        }

        protected override bool ApplyNumericControl(byte controlId, float delta)
        {
            // The stepper sends ±1 or ±10 per click and ±NumericStepper.LimitDelta for MIN/MAX; the server bounds it
            // (TECH_DEBT §1.19), and the release setter clamps the result to the valve's range.
            if (controlId != MachineInterfaceControlIds.Atmos.TargetPressure || Canister == null || Canister.IsBurst
                || Wrapped || float.IsNaN(delta) || float.IsInfinity(delta))
            {
                return false;
            }

            float step = Mathf.Clamp(delta, -Components.NumericStepper.LimitDelta, Components.NumericStepper.LimitDelta)
                * CanisterRelease.ReleaseStepKpa;
            Canister.ServerSetReleasePressure(Canister.ReleasePressureKpa + step);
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
        private void TargetOpenInterface(NetworkConnection conn, CanisterInterfaceSnapshot snapshot)
        {
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, CanisterInterfaceSnapshot snapshot)
        {
            DispatchClientRefresh(conn, snapshot);
        }

        private CanisterInterfaceSnapshot BuildSnapshot()
        {
            GasCanister canister = Canister;
            CanisterContents contents = canister != null ? canister.Contents : null;
            float total = contents != null ? contents.TotalMoles : 0f;
            CanisterScenario scenario = canister == null ? CanisterScenario.Empty
                : canister.IsBurst ? CanisterScenario.Burst
                : canister.IsStraining ? CanisterScenario.Straining
                : canister.LeakFlow > 0f ? CanisterScenario.Leaking
                : canister.IsNearLimit ? CanisterScenario.NearLimit
                : total <= 0.01f ? CanisterScenario.Empty
                : canister.ValveFlow > 0f ? CanisterScenario.Releasing
                : CanisterScenario.Holding;

            _contents.Clear();
            // Gases from the registry, so a new reagent with a gas form shows here with no panel change.
            GasPanelRow[] gases = contents != null && total > 0f ? GasPanelReadings.BuildRows() : NoGases;
            foreach (GasPanelRow gas in gases)
            {
                float share = gas.Id < contents.Moles.Length ? contents.Moles[gas.Id] / total : 0f;
                if (share < 0.005f)
                {
                    continue;
                }

                if (_contents.Length > 0)
                {
                    _contents.Append(" · ");
                }

                _contents.Append(gas.Symbol).Append(' ').Append(Mathf.RoundToInt(share * 100f)).Append('%');
            }

            return new CanisterInterfaceSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                ModelLabel = _modelLabel,
                DeviceTitle = _deviceTitle,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, _deviceKind),
                Scenario = (byte)scenario,
                ValveOpen = canister != null && canister.IsValveOpen,
                ReleasePressureKpa = canister != null ? canister.ReleasePressureKpa : CanisterRelease.DefaultReleaseKpa,
                TankPressureKpa = canister != null && contents != null ? contents.PressureKpa : 0f,
                LimitKpa = canister != null ? canister.ServerLimitKpa : 0f,
                RoomPressureKpa = canister != null ? canister.ServerRoomPressureKpa : 0f,
                ReleaseFlow = canister != null ? canister.ValveFlow : 0f,
                LeakFlow = canister != null ? canister.LeakFlow : 0f,
                Holes = (byte)(canister != null ? canister.Holes.Count : 0),
                Contents = _contents.ToString(),
            };
        }
    }
}
