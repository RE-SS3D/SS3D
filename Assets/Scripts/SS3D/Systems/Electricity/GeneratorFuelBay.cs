using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Shuts a generator's fuel bay to the inventory's own container commands: sheets go in and out through the machine.
    /// On the bay rather than the machine, where it would make the generator something a disposal parcel can wrap.
    /// </summary>
    [RequireComponent(typeof(AttachedContainer))]
    public sealed class GeneratorFuelBay : MonoBehaviour, IStorageAccessGate
    {
        public bool AllowsStorageAccess => false;
    }
}
