using SS3D.Core;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Server: a container's <see cref="HazardKind.SmallBlast"/> (chemistry §6) through the general blast model, at the
    /// container's tile with a small yield: half a minibomb, enough to break the tile's windows and throw what stands beside
    /// it, not to hole a wall (2026-12_matter-model.md, Decision 20).
    /// </summary>
    public static class ContainerBlast
    {
        public const float Yield = 45f;
        public const float Falloff = 30f;

        public static void HandleHazard(SubstanceContainer container, HazardKind hazard, Vector3 position)
        {
            if (hazard != HazardKind.SmallBlast || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null
                || tiles.QueryService == null || !SubSystems.TryGet(out StructuralDamageSubSystem structural))
            {
                return;
            }

            structural.ResolveBlast(tiles.QueryService.WorldToTile(position, tiles.CurrentMap.MapId), Yield, Falloff, smallSound: true);
        }
    }
}
