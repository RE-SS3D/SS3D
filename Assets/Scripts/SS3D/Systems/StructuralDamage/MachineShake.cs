using SS3D.Core;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// What a machine that still stands shows of a hit besides its dents: it rocks (<see cref="HitWobble"/>), its window breaks
    /// and what stands behind that is shaken loose (<see cref="MachineGlass"/>). <see cref="StructuralDamageService"/> calls it
    /// for every hit, a blast's included.
    /// </summary>
    internal static class MachineShake
    {
        /// <summary>Server: a hit of <paramref name="force"/> took the machine from one stage to another, or left it at its stage.</summary>
        /// <param name="along">The way the hit was travelling (world); zero for a blast.</param>
        public static void ServerShow(PlacedTileObject placed, StructuralIntegrityStage before, StructuralIntegrityStage after,
            Vector3 along, float force, StructuralDamageSource source)
        {
            if (placed.TryGetComponent(out HitWobble wobble) && wobble.NetworkObject != null && wobble.IsSpawned)
            {
                wobble.ServerHit(along, force);
            }

            if (!placed.TryGetComponent(out MachineGlass glass) || !glass.IsBrokenAt(after))
            {
                return;
            }

            glass.ServerNotifyHitOpen();
            if (!glass.IsBrokenAt(before) && SubSystems.TryGet(out TileSubSystem tiles) && tiles.IsServerInitialized)
            {
                tiles.ServerNotifyStructuralImpact(glass.BurstPoint, Vector3.zero, StructuralMaterial.Glass,
                    StructuralImpactCues.Break(source));
            }
        }
    }
}
