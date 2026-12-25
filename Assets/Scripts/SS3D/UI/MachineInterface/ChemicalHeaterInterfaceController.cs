using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>The chemical heater's panel (UI bible "Chemical heater"; chemistry §10): the target, the switch and the vessel.</summary>
    [RequireComponent(typeof(ChemicalHeater))]
    public sealed class ChemicalHeaterInterfaceController : VesselMachineInterfaceBehaviour
    {
        private const string DeviceKind = "Chemical Heater";

        private ChemicalHeater Heater => (ChemicalHeater)Machine;

        public override string InterfaceId => MachineInterfaceIds.ChemicalHeater;

        protected override bool ServerPress(byte controlId, int value, HumanInventory presser)
        {
            switch (controlId)
            {
                case MachineInterfaceControlIds.Heater.Step:
                    Heater.ServerStepTarget(value);
                    return true;
                case MachineInterfaceControlIds.Heater.Switch:
                    Heater.ServerSwitch(value != 0);
                    return true;
                case MachineInterfaceControlIds.Heater.TakeOut:
                    return ServerTakeOut(presser);
                default:
                    return false;
            }
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        private ChemicalHeaterInterfaceSnapshot BuildSnapshot()
        {
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            RecipeRow waiting = Heater.Waiting;
            return new ChemicalHeaterInterfaceSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, DeviceKind),
                On = Heater.SwitchedOn,
                TargetCelsius = Heater.TargetCelsius,
                WaitsFor = waiting != null && waiting.Results.Count > 0 ? VesselSnapshot.Row(registry, waiting.Results[0].Reagent).Name : string.Empty,
                WaitsForKelvin = waiting?.Rate.MinimumKelvin ?? 0f,
                Made = Heater.Made != ReagentRegistry.None ? VesselSnapshot.Row(registry, Heater.Made).Name : string.Empty,
                FireKelvin = Heater.CatchesFireAtKelvin,
                Vessel = VesselSnapshot.Of(Heater.Vessel),
            };
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, ChemicalHeaterInterfaceSnapshot snapshot) => DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, ChemicalHeaterInterfaceSnapshot snapshot) => DispatchClientRefresh(conn, snapshot);
    }
}
