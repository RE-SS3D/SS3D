using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    public sealed partial class StructuralDamageService
    {
        private static readonly TileLayer[] AllLayers = (TileLayer[])Enum.GetValues(typeof(TileLayer));
        private static readonly Direction[] AllDirections = (Direction[])Enum.GetValues(typeof(Direction));

        /// <summary>Called after blast traversal, so a new hull hole cannot erase the wave's path.</summary>
        public void ApplyBlastFloorDamage(TileCoord coord, float force)
        {
            if (_query == null || _construction == null || !float.IsFinite(force) || force <= 0f) return;
            // Damage Plenum before Turf so RemoveDestroyedFloor knows whether hull plating survives.
            DamageFloorLayer(coord, TileLayer.Plenum, force);
            DamageFloorLayer(coord, TileLayer.Turf, force);
        }

        /// <summary>Tears up the floor tile at <paramref name="coord"/>, with its debris and sound; the plating under it stays.</summary>
        public bool DestroyFloor(TileCoord coord)
        {
            if (_query == null || _construction == null
                || !_query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant occupant)
                || occupant is not PlacedTileObject placed || TileRemovalSchedule.Contains(placed)
                || !StructuralIntegrityRules.IsBlastFloor(placed.tileObjectSO))
            {
                return false;
            }

            float force = StructuralIntegrityRules.ResolveMaxIntegrity(placed.tileObjectSO);
            placed.ServerSetIntegrity(0f, StructuralIntegrityStage.Destroyed);
            RemoveDestroyedFloor(placed, coord, force);
            return true;
        }

        private void DamageFloorLayer(TileCoord coord, TileLayer layer, float force)
        {
            if (!_query.TryGetOccupant(coord, layer, Direction.North, out ITileOccupant occupant)
                || occupant is not PlacedTileObject placed || !StructuralIntegrityRules.IsBlastFloor(placed.tileObjectSO)) return;
            float max = StructuralIntegrityRules.ResolveMaxIntegrity(placed.tileObjectSO);
            EnsureInitialized(placed, max);
            float remaining = Mathf.Max(0f, placed.IntegrityRemaining - force);
            StructuralIntegrityStage stage = StructuralIntegrityRules.StageFromRemaining(remaining, max);
            placed.ServerSetIntegrity(remaining, stage);
            if (stage != StructuralIntegrityStage.Destroyed || TryDeferDemolition(placed, coord, force, DemolitionKind.Floor)) return;
            RemoveDestroyedFloor(placed, coord, force);
        }

        private void RemoveDestroyedFloor(PlacedTileObject placed, TileCoord coord, float force)
        {
            TileLayer layer = placed.Layer;
            TileObjectSo so = placed.tileObjectSO;
            Vector3 dropPosition = placed.transform.position;
            float dropYaw = placed.transform.eulerAngles.y;

            // Plenum removal also destroys unsupported machines/storage: release items first.
            if (layer == TileLayer.Plenum) ReleaseUnsupportedContents(coord);
            Vector3 world = _query.TileToWorld(coord);
            StructuralMaterial material = StructuralMaterials.Resolve(so);
            ClearResult result = _construction.TryClearTile(world, layer, placed.Direction);
            if (result.Success && layer == TileLayer.Turf)
                _salvage.SpawnDestroyed(so, dropPosition, dropYaw, StructuralDamageSource.Blast, force, HasSurvivingPlenum(coord));
            if (result.Success && SubSystems.TryGet(out TileSubSystem tiles) && tiles.IsServerInitialized)
                tiles.ServerNotifyStructuralImpact(world + Vector3.up * 0.05f, Vector3.zero,
                    material, StructuralImpactCue.BlastBreak);
        }

        private void ReleaseUnsupportedContents(TileCoord coord)
        {
            HashSet<PlacedTileObject> seen = new();
            foreach (TileLayer layer in AllLayers)
                foreach (Direction direction in AllDirections)
                {
                    if (!_query.TryGetOccupant(coord, layer, direction, out ITileOccupant occupant)
                        || occupant is not PlacedTileObject placed || !seen.Add(placed)) continue;
                    foreach (AttachedContainer container in placed.GetComponentsInChildren<AttachedContainer>(true))
                        if (container.GetComponentInParent<Item>() == null) container.ReleaseForDestruction();
                }
        }
    }
}
