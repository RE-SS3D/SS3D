using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Shuts a machine's own place (a generator's fuel bay, a vehicle's keyhole) to the inventory's container commands: things go
    /// in and out only through the machine, which checks who does it and what with. On the place rather than the machine, where
    /// it would shut the machine's other containers too, and make it something a disposal parcel can wrap.
    /// </summary>
    [RequireComponent(typeof(AttachedContainer))]
    public sealed class ShutContainer : MonoBehaviour, IStorageAccessGate
    {
        public bool AllowsStorageAccess => false;
    }
}
