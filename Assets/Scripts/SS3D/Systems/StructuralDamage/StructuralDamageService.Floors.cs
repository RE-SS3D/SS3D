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
            if (!PlatingIsHeld(coord)) DamageFloorLayer(coord, TileLayer.Plenum, force);
            bool openFloor = !_query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant cover)
                || (cover is PlacedTileObject { tileObjectSO: { genericType: TileObjectGenericType.Floor } });
            bool barePlating = cover == null;
            float through = DamageFloorLayer(coord, TileLayer.Turf, force);
            if (through <= 0f) through = ForceThroughDestroyedTurf(coord, force);
            if (through > 0f) DamageUnderTurf(coord, force, through);
            DamagePipesAndCables(coord, barePlating ? force : through, openFloor ? force : through);
        }

        /// <summary>Whether furniture on the tile keeps its hull whole (<see cref="TileObjectSo.holdsPlating"/>).</summary>
        private bool PlatingIsHeld(TileCoord coord) =>
            _query.TryGetOccupant(coord, TileLayer.FurnitureBase, Direction.North, out ITileOccupant occupant)
            && occupant is PlacedTileObject placed && placed.tileObjectSO != null && placed.tileObjectSO.holdsPlating;

        /// <summary>
        /// What gets past an airlock, window or wall this blast destroyed and that is still waiting to come off the map.
        /// A girder is an open skeleton, so a wall stripped to one lets the rest through as well. 0 under a window that lost
        /// only its glass: the frame took no more than it could hold.
        /// </summary>
        private float ForceThroughDestroyedTurf(TileCoord coord, float force)
        {
            if (!_query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant occupant)
                || occupant is not PlacedTileObject turf
                || !_pendingByPlaced.TryGetValue(turf, out PendingDemolition queued) || queued.Kind != DemolitionKind.Structure) return 0f;
            return Mathf.Max(0f, force - StructuralIntegrityRules.ResolveMaxIntegrity(turf.tileObjectSO));
        }

        /// <summary>
        /// The turf went in this blast. An open firelock is part of that doorway, so it takes the whole force as a shut one
        /// does; a disposal pipe takes what the turf didn't.
        /// </summary>
        private void DamageUnderTurf(TileCoord coord, float force, float through)
        {
            if (StructuralHitResolver.TryGetFirelock(_query, coord, open: true, out PlacedTileObject firelock))
                TryApplyStructuralDamage(new StructuralHitTarget(firelock, StructuralPiece.Whole), coord, force, StructuralDamageSource.Blast);
            if (_query.TryGetOccupant(coord, TileLayer.Disposal, Direction.North, out ITileOccupant below)
                && below is PlacedTileObject pipe && StructuralIntegrityRules.IsStructural(pipe))
                TryApplyStructuralDamage(new StructuralHitTarget(pipe, StructuralPiece.Whole), coord, through, StructuralDamageSource.Blast);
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

        /// <returns>The force left over once the layer is destroyed; 0 while it stands.</returns>
        private float DamageFloorLayer(TileCoord coord, TileLayer layer, float force)
        {
            if (!_query.TryGetOccupant(coord, layer, Direction.North, out ITileOccupant occupant)
                || occupant is not PlacedTileObject placed || !StructuralIntegrityRules.IsBlastFloor(placed.tileObjectSO)) return 0f;
            float max = StructuralIntegrityRules.ResolveMaxIntegrity(placed.tileObjectSO);
            EnsureInitialized(placed, max);
            float through = Mathf.Max(0f, force - placed.IntegrityRemaining);
            float remaining = Mathf.Max(0f, placed.IntegrityRemaining - force);
            StructuralIntegrityStage stage = StructuralIntegrityRules.StageFromRemaining(remaining, max);
            placed.ServerSetIntegrity(remaining, stage);
            if (stage != StructuralIntegrityStage.Destroyed) return 0f;
            if (!TryDeferDemolition(placed, coord, force, DemolitionKind.Floor))
                RemoveDestroyedFloor(placed, coord, force);
            return through;
        }

        private void RemoveDestroyedFloor(PlacedTileObject placed, TileCoord coord, float force)
        {
            TileLayer layer = placed.Layer;
            TileObjectSo so = placed.tileObjectSO;
            Vector3 dropPosition = placed.transform.position;
            float dropYaw = placed.transform.eulerAngles.y;

            // Plenum removal also destroys unsupported machines/storage: release items first.
            if (layer == TileLayer.Plenum) ReleaseUnsupportedContents(coord, force);
            Vector3 world = _query.TileToWorld(coord);
            StructuralMaterial material = StructuralMaterials.Resolve(so);
            ClearResult result = _construction.On(coord.MapId).TryClearTile(coord.Centre, layer, placed.Direction);
            if (result.Success && layer == TileLayer.Turf)
                _salvage.SpawnDestroyed(so, dropPosition, dropYaw, StructuralDamageSource.Blast, force, HasSurvivingPlenum(coord));
            if (result.Success && SubSystems.TryGet(out TileSubSystem tiles) && tiles.IsServerInitialized)
                tiles.ServerNotifyStructuralImpact(world + Vector3.up * 0.05f, Vector3.zero,
                    material, StructuralImpactCue.BlastBreak);
        }

        private void ReleaseUnsupportedContents(TileCoord coord, float force)
        {
            HashSet<PlacedTileObject> seen = new();
            foreach (TileLayer layer in AllLayers)
                foreach (Direction direction in AllDirections)
                {
                    if (!_query.TryGetOccupant(coord, layer, direction, out ITileOccupant occupant)
                        || occupant is not PlacedTileObject placed || !seen.Add(placed)) continue;
                    foreach (AttachedContainer container in placed.GetComponentsInChildren<AttachedContainer>(true))
                        if (container.GetComponentInParent<Item>() == null) BlastLooseItems.Empty(container, force);
                }
        }
    }
}
