using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The floor under a point as the ledger sees it, for what lands on it from the air: condensation (2026-12_matter-model.md
    /// Decision 70). The liquids system implements it, so atmos reaches the floor through Substances and not its folder.
    /// </summary>
    public interface ICellFloor
    {
        /// <summary>The ledger site of the floor under <paramref name="world"/>; false where liquid can't lie (space, lattice).</summary>
        bool TryGetSite(Vector3 world, out MatterSite site);
    }
}
