using SS3D.Systems.Furniture;
using SS3D.Systems.Tile;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// What a blast does to the things fixed to the station: wall mounts, machine casings, pipes and cables. Anything not
    /// marked <see cref="TileObjectSo.indestructible"/> can be blown off the map (owner, 2026-12-23).
    /// </summary>
    public sealed partial class StructuralDamageService
    {
        private static readonly TileLayer[] UnderfloorLayers =
        {
            TileLayer.Wire, TileLayer.PipeMiddle, TileLayer.PipeLeft, TileLayer.PipeRight, TileLayer.PipeManifold,
        };

        private void DamageMount(PlacedTileObject mount, TileCoord coord, float force)
        {
            if (mount.TryGetComponent(out BreakableDevice device))
                DamageCasing(mount, device, coord, force);
            else
                DamageFitting(mount, coord, force);
        }

        /// <summary>
        /// A blast that breaks a casing leaves its wreck; one with force left over to break it a second time takes the
        /// wreck as well. It breaks first either way, so a canister bursts and a fuel tank goes off.
        /// </summary>
        /// <param name="home">The tile it is registered on, which a dragged machine may not stand on.</param>
        private void DamageCasing(PlacedTileObject placed, BreakableDevice device, TileCoord home, float force)
        {
            float left = force - (device.IsBroken ? 0f : device.Integrity);
            device.ServerApplyDamage(force, StructuralDamageSource.Blast);
            if (placed == null || !device.IsBroken || left < device.MaxIntegrity
                || placed.tileObjectSO == null || placed.tileObjectSO.indestructible || _pendingByPlaced.ContainsKey(placed))
            {
                return;
            }

            Destroy(placed, home, StructuralDamageSource.Blast, force);
        }

        /// <param name="underfloor">Force reaching what the turf covers.</param>
        /// <param name="surface">Force reaching a pump, valve or pipe standing on the floor.</param>
        private void DamagePipesAndCables(TileCoord coord, float underfloor, float surface)
        {
            // A plenum on its way out takes everything on the tile with it.
            if (surface <= 0f || !HasSurvivingPlenum(coord))
                return;

            DamageFitting(coord, TileLayer.PipeSurface, surface);
            foreach (TileLayer layer in UnderfloorLayers)
                DamageFitting(coord, layer, underfloor);
        }

        private void DamageFitting(TileCoord coord, TileLayer layer, float force)
        {
            if (_query.TryGetOccupant(coord, layer, Direction.North, out ITileOccupant occupant)
                && occupant is PlacedTileObject fitting)
            {
                DamageFitting(fitting, coord, force);
            }
        }

        private void DamageFitting(PlacedTileObject fitting, TileCoord coord, float force)
        {
            if (StructuralIntegrityRules.IsBlastFitting(fitting.tileObjectSO))
                TryApplyStructuralDamage(new StructuralHitTarget(fitting, StructuralPiece.Whole), coord, force, StructuralDamageSource.Blast);
        }
    }
}
