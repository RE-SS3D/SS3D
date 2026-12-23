using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Gravity;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The gravity generator's panel (/tg/ <c>GravityGenerator.jsx</c>, design gravity.md §3; the UI bible's "Gravity
    /// generator" page): the breaker, the gravity charge and its Charge Mode, and the room's power. It opens without
    /// power, as /tg/'s does (<c>INTERACT_MACHINE_OFFLINE</c>), so a crew can see why gravity is going and turn the
    /// breaker back on; it has no ID gate. It closes when its viewer can no longer work it.
    /// </summary>
    [RequireComponent(typeof(GravityGenerator))]
    public sealed class GravityGeneratorInterfaceController : MachineInterfaceBehaviour
    {
        private readonly List<NetworkConnection> _viewerScratch = new();
        private GravityGenerator _generator;

        private GravityGenerator Generator => _generator != null ? _generator : _generator = GetComponent<GravityGenerator>();

        public override string InterfaceId => MachineInterfaceIds.GravityGenerator;

        public override bool ScreenPowered => true;

        /// <summary>Whoever drifted out of reach or was knocked down loses the panel: its breaker drops the whole station.</summary>
        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                if (!IsGhostViewer(conn) && !CanOperate(conn))
                    ServerCloseForViewer(conn);
            }

            base.OnInterfaceTick();
        }

        protected override bool ApplyControl(byte controlId, bool value)
        {
            // An admin ghost has no hand to press with; with Admin Interact on, its screens work anyway (observer.md §3).
            if (controlId != MachineInterfaceControlIds.Gravity.Breaker || !Generator.Operational
                || (!ViewerBypassesLocks(LastControlConnection) && !CanOperate(LastControlConnection)))
                return false;

            // The wanted state, not a toggle: two viewers pressing at once agree.
            Generator.ServerSetBreaker(value);
            RefreshAllViewers();
            return true;
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, GravityGeneratorInterfaceSnapshot snapshot) =>
            DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, GravityGeneratorInterfaceSnapshot snapshot) =>
            DispatchClientRefresh(conn, snapshot);

        private bool CanOperate(NetworkConnection conn) => MachineInterfaceOperatorResolver.TryResolveOperator(conn, gameObject, out _);

        private GravityGeneratorInterfaceSnapshot BuildSnapshot()
        {
            GravityGenerator generator = Generator;
            return new GravityGeneratorInterfaceSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, GravityGeneratorInterfaceViewModel.DefaultDeviceKind),
                Operational = generator.Operational,
                Breaker = generator.Breaker,
                On = generator.ProducesGravity,
                ChargingState = (byte)generator.Charging,
                ChargePercent = (byte)Mathf.Clamp(generator.Charge, 0, 100),
                Powered = generator.Powered,
            };
        }
    }
}
