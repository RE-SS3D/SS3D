using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Electricity;
using SS3D.Systems.Supermatter;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The supermatter monitor console (electricity.md §2, /tg/ <c>sm_monitor</c>): read-only and open to
    /// anyone, on its area's Equipment power. It reads the nearest crystal's <see cref="SupermatterModel"/> and
    /// sends a snapshot only while a panel is open, once per crystal step (plan decisions 39–42).
    /// </summary>
    public sealed class SupermatterMonitorController : MachineInterfaceBehaviour
    {
        [SerializeField]
        private string _modelLabel = "SM-1 · supermatter monitor";

        [SerializeField]
        [Tooltip("Device kind shown after the room name, e.g. \"Engine Room — Supermatter Monitor\".")]
        private string _deviceKind = SupermatterMonitorViewModel.DefaultDeviceKind;

        private BasicPowerConsumer _powerConsumer;
        private SupermatterCrystal _crystal;
        private float _lastClock = -1f;
        private bool _lastPowered;

        public override string InterfaceId => MachineInterfaceIds.SupermatterMonitor;

        public bool IsPowered => PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Allow);

        protected override bool IsConsole => IsPowered;

        protected override void OnAwake()
        {
            base.OnAwake();
            _powerConsumer = GetComponent<BasicPowerConsumer>();
        }

        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override void OnInterfaceTick()
        {
            // The crystal steps twice a second and the panel ticks five times: send only what changed.
            SupermatterCrystal crystal = FindCrystal();
            float clock = crystal != null ? crystal.Model.Clock : -1f;
            bool powered = IsPowered;
            if (clock == _lastClock && powered == _lastPowered)
            {
                return;
            }

            _lastClock = clock;
            _lastPowered = powered;
            base.OnInterfaceTick();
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
        private void TargetOpenInterface(NetworkConnection conn, SupermatterMonitorSnapshot snapshot)
        {
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, SupermatterMonitorSnapshot snapshot)
        {
            DispatchClientRefresh(conn, snapshot);
        }

        private SupermatterMonitorSnapshot BuildSnapshot()
        {
            var snapshot = new SupermatterMonitorSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                ModelLabel = _modelLabel,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, _deviceKind),
                Powered = IsPowered,
            };

            SupermatterCrystal crystal = FindCrystal();
            SupermatterMonitorSnapshotBuilder.Fill(
                ref snapshot,
                crystal != null ? crystal.Model : null,
                crystal != null ? crystal.CountdownRemainingSeconds : 0f,
                GasPanelReadings.BuildRows());
            return snapshot;
        }

        /// <summary>The nearest crystal on the server; /tg/'s monitor picks one from the station's list.</summary>
        private SupermatterCrystal FindCrystal()
        {
            if (_crystal != null && _crystal.isActiveAndEnabled)
            {
                return _crystal;
            }

            _crystal = null;
            float best = float.MaxValue;
            IReadOnlyList<SupermatterCrystal> crystals = SceneRegistry<SupermatterCrystal>.All;
            for (int i = 0; i < crystals.Count; i++)
            {
                SupermatterCrystal candidate = crystals[i];
                if (candidate == null)
                {
                    continue;
                }

                float distance = (candidate.transform.position - transform.position).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    _crystal = candidate;
                }
            }

            return _crystal;
        }
    }
}
