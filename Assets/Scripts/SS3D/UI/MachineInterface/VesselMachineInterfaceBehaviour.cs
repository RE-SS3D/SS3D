using SS3D.Systems.Chemistry;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>The panel of a machine a vessel sits in (chemistry §10). Take out hands the vessel over.</summary>
    [RequireComponent(typeof(VesselMachine))]
    public abstract class VesselMachineInterfaceBehaviour : HandWorkedInterfaceBehaviour
    {
        private VesselMachine _machine;

        protected VesselMachine Machine => _machine != null ? _machine : _machine = GetComponent<VesselMachine>();

        /// <summary>Server: the vessel out into a free hand of <paramref name="presser"/>.</summary>
        protected bool ServerTakeOut(HumanInventory presser) => Machine.ServerTakeOut(FreeHand(presser));
    }
}
