using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Inventory.Cooler
{
    /// <summary>
    /// Marks an item as a water cooler's jug: the big glass bottle a <see cref="WaterCooler"/> takes on its head. On its own it
    /// is an ordinary vessel (it fills at a sink, pours into a bucket and is poured from like a beaker); this is only what
    /// the cooler's socket recognises.
    /// </summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class WaterJug : MonoBehaviour
    {
        private SubstanceContainer _vessel;

        /// <summary>What the jug holds.</summary>
        public SubstanceContainer Vessel => _vessel != null ? _vessel : _vessel = GetComponent<SubstanceContainer>();
    }
}
