using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>The ChemMaster's panel (UI bible "ChemMaster"; chemistry §10): what goes in, pills or bottles, how big, and make.</summary>
    [RequireComponent(typeof(ChemMaster))]
    public sealed class ChemMasterInterfaceController : VesselMachineInterfaceBehaviour
    {
        private const string DeviceKind = "ChemMaster";

        private ChemMaster Master => (ChemMaster)Machine;

        public override string InterfaceId => MachineInterfaceIds.ChemMaster;

        protected override bool ServerPress(byte controlId, int value, HumanInventory presser)
        {
            switch (controlId)
            {
                case MachineInterfaceControlIds.ChemMaster.Pick:
                    return value >= 0 && value < ReagentRegistry.None && Master.ServerTogglePick((ushort)value);
                case MachineInterfaceControlIds.ChemMaster.Bottles:
                    return Master.ServerSetBottles(value != 0);
                case MachineInterfaceControlIds.ChemMaster.Size:
                    return Master.ServerSetSize(value);
                case MachineInterfaceControlIds.ChemMaster.Make:
                    return Master.ServerStart();
                case MachineInterfaceControlIds.ChemMaster.Stop:
                    Master.ServerStop();
                    return true;
                case MachineInterfaceControlIds.ChemMaster.TakeOut:
                    return ServerTakeOut(presser);
                default:
                    return false;
            }
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        private ChemMasterInterfaceSnapshot BuildSnapshot()
        {
            SubstanceContainer vessel = Master.Vessel;
            var reagents = new List<ushort>();
            var picked = new List<bool>();
            float pickedMl = 0f;
            if (vessel != null)
            {
                // The same rows, in the same order, as VesselSnapshot.ContentsOf.
                foreach (MixtureEntry entry in vessel.Entries)
                {
                    if (entry.VolumeMl > SubstanceConstants.VolumeEpsilonMl)
                    {
                        reagents.Add(entry.Reagent);
                        picked.Add(Master.IsPicked(entry.Reagent));
                        pickedMl += Master.IsPicked(entry.Reagent) ? entry.VolumeMl : 0f;
                    }
                }
            }

            return new ChemMasterInterfaceSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, DeviceKind),
                Bottles = Master.Bottles,
                SizeIndex = Master.SizeIndex,
                Count = Master.Count,
                Main = VesselSnapshot.Row(SubstancesSubSystem.CurrentRegistry, Master.MainReagent).Name,
                PickedMl = pickedMl,
                Planned = Master.Planned,
                Made = Master.Made,
                Vessel = VesselSnapshot.Of(vessel),
                Reagents = reagents.ToArray(),
                Picked = picked.ToArray(),
            };
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, ChemMasterInterfaceSnapshot snapshot) => DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, ChemMasterInterfaceSnapshot snapshot) => DispatchClientRefresh(conn, snapshot);
    }
}
