using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// A disposal unit's window (design disposal.md §2): state, pressure, the handle, the pump switch and Eject. It closes
    /// when its viewer can no longer reach or use their hand.
    /// </summary>
    [RequireComponent(typeof(DisposalUnit))]
    public sealed class DisposalUnitInterfaceController : MachineInterfaceBehaviour
    {
        /// <summary>Below putting a held item or a dragged body in, above climbing in.</summary>
        private const int OpenPriority = 30;

        private readonly List<NetworkConnection> _viewerScratch = new();
        private DisposalUnit _unit;

        private DisposalUnit Unit => _unit != null ? _unit : _unit = GetComponent<DisposalUnit>();

        public override string InterfaceId => MachineInterfaceIds.DisposalUnit;

        /// <summary>The window works without power (electricity.md §4).</summary>
        public override bool ScreenPowered => true;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new OpenMachineInterfaceInteraction(OpenPriority) };

        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                if (!TryGetOperator(conn, out _))
                {
                    ServerCloseForViewer(conn);
                }
            }

            base.OnInterfaceTick();
        }

        protected override bool ApplyControl(byte controlId, bool value)
        {
            if (!TryGetOperator(LastControlConnection, out NetworkObject actor))
            {
                return false;
            }

            // The wanted state, not a toggle: two viewers pressing at once agree.
            switch (controlId)
            {
                case MachineInterfaceControlIds.Disposal.Handle:
                    Unit.ServerSetHandle(value, actor);
                    break;
                case MachineInterfaceControlIds.Disposal.Pump:
                    Unit.ServerSetPump(value, actor);
                    break;
                default:
                    return false;
            }

            RefreshAllViewers();
            return true;
        }

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            if (controlId != MachineInterfaceControlIds.Disposal.Eject
                || !TryGetOperator(LastControlConnection, out NetworkObject actor))
            {
                return false;
            }

            Unit.ServerEject(actor);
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

        /// <summary>The viewer's body, if it can still work the unit: hand in reach and usable, and not inside anything.</summary>
        private bool TryGetOperator(NetworkConnection conn, out NetworkObject actor)
        {
            actor = null;
            if (conn == null || !MachineInterfaceOperatorResolver.TryResolveInventory(conn, out HumanInventory inventory)
                || inventory.Hands == null || inventory.Hands.SelectedHand == null)
            {
                return false;
            }

            Hand hand = inventory.Hands.SelectedHand;
            if (!hand.CanUseHand || !hand.CanInteract(gameObject) || StowRegistry.IsStowed(inventory.gameObject))
            {
                return false;
            }

            actor = inventory.NetworkObject;
            return true;
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, DisposalUnitInterfaceSnapshot snapshot)
        {
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, DisposalUnitInterfaceSnapshot snapshot)
        {
            DispatchClientRefresh(conn, snapshot);
        }

        private DisposalUnitInterfaceSnapshot BuildSnapshot()
        {
            DisposalUnit unit = Unit;
            return new DisposalUnitInterfaceSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, DisposalUnitInterfaceViewModel.DefaultDeviceKind),
                Charging = unit.Charging,
                Full = unit.Full,
                HandleDown = unit.HandleDown,
                Loaded = unit.Loaded,
                Flushing = unit.Flushing,
                PressurePercent = (byte)unit.PressurePercent,
            };
        }
    }
}
