using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Botany;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>The biogenerator's panel (botany.md §7): a press pours the vessel's own amount of a fertiliser out of the biomass.</summary>
    [RequireComponent(typeof(Biogenerator))]
    public sealed class BiogeneratorInterfaceController : VesselMachineInterfaceBehaviour
    {
        private const string DeviceKind = "Biogenerator";

        /// <summary>How long a press shows as just poured.</summary>
        private const float PouredShowsSeconds = 1.5f;

        private int _poured = -1;
        private float _pouredAt;

        public override string InterfaceId => MachineInterfaceIds.Biogenerator;

        private Biogenerator Generator => (Biogenerator)Machine;

        protected override bool ServerPress(byte controlId, int value, HumanInventory presser)
        {
            switch (controlId)
            {
                case MachineInterfaceControlIds.Biogenerator.Pour:
                    if (Generator.ServerPour(value) <= 0f)
                    {
                        return false;
                    }

                    _poured = value;
                    _pouredAt = Time.time;
                    return true;
                case MachineInterfaceControlIds.Biogenerator.Amount:
                    if (Generator.Vessel == null)
                    {
                        return false;
                    }

                    Generator.Vessel.ServerSetStep(value);
                    return true;
                case MachineInterfaceControlIds.Biogenerator.TakeOut:
                    return ServerTakeOut(presser);
                default:
                    return false;
            }
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        private BiogeneratorInterfaceSnapshot BuildSnapshot()
        {
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            var products = new DispenserReagentRow[BiogeneratorRules.Products.Length];
            for (int i = 0; i < products.Length; i++)
            {
                products[i] = VesselSnapshot.Row(registry, Generator.ReagentOf(i));
                products[i].Ml = Generator.Biomass / BiogeneratorRules.Products[i].Cost;
            }

            SubstanceContainer vessel = Generator.Vessel;
            var steps = new int[vessel != null ? vessel.TransferStepsMl.Count : 0];
            for (int i = 0; i < steps.Length; i++)
            {
                steps[i] = vessel.TransferStepsMl[i];
            }

            return new BiogeneratorInterfaceSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, DeviceKind),
                Products = products,
                Biomass = Generator.Biomass,
                Waiting = Generator.Waiting,
                PouredProduct = Time.time - _pouredAt < PouredShowsSeconds ? _poured : -1,
                StepsMl = steps,
                StepIndex = vessel != null ? vessel.StepIndex : -1,
                Vessel = VesselSnapshot.Of(vessel),
            };
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, BiogeneratorInterfaceSnapshot snapshot) => DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, BiogeneratorInterfaceSnapshot snapshot) => DispatchClientRefresh(conn, snapshot);
    }
}
