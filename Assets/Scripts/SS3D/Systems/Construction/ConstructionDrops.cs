using SS3D.Systems.Assembly;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Forwarding facade to <see cref="AssemblyItemSpawner"/>, as <see cref="ConstructionToolAudio"/> is to the tool
    /// sounds, so <c>Furniture</c> drops what it takes apart without depending on <c>Assembly</c>, which depends on it.
    /// </summary>
    public static class ConstructionDrops
    {
        /// <inheritdoc cref="AssemblyItemSpawner.SpawnDropped"/>
        public static Item SpawnDropped(string assetName, Vector3 worldPosition, float yawDegrees, bool snapToSurface = true) =>
            AssemblyItemSpawner.SpawnDropped(assetName, 1, worldPosition, yawDegrees, snapToSurface: snapToSurface);
    }
}
