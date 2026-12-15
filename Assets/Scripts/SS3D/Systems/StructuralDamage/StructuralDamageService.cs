using System.Collections.Generic;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Systems.Assembly;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Applies per-tile structural integrity damage and clears destroyed occupants.
    /// </summary>
    public sealed partial class StructuralDamageService : IStructuralDamageService
    {
        private readonly ITileQueryService _query;
        private readonly IConstructionService _construction;
        private readonly List<StructuralHitTarget> _pieces = new(3);
        private readonly List<PlacedTileObject> _visitors = new();
        private readonly List<StructuralSalvageDrop> _salvageDrops = new(2);

        // A blast's shared reads (BeginBlast): the furniture dragged off its tile, indexed once, and the tiles whose
        // state changed, told to atmos once each at the end.
        private readonly Dictionary<TileCoord, List<PlacedTileObject>> _blastVisitors = new();
        private readonly Dictionary<TileCoord, List<BreakableDevice>> _blastLooseDevices = new();
        private readonly HashSet<Vector3Int> _blastNotices = new();
        private readonly List<Vector3Int> _blastNoticeOrder = new();
        private bool _inBlast;
        private bool _blastVisitorsIndexed;
        private bool _blastLooseIndexed;

        /// <summary>
        /// Maximum salvage items spawned across a single blast demolition wave so large explosions
        /// do not flood the server with networked item Rigidbodies. Non-blast destruction is uncapped.
        /// </summary>
        public const int MaxBlastSalvageSpawns = 24;

        /// <summary>
        /// Structures blasts have destroyed since the last <see cref="TakeBlastDestroyedCount"/>. A big blast breaks
        /// hundreds, and a log line each cost tens of milliseconds (the editor takes a stack trace per line), so the
        /// blast logs one summary instead.
        /// </summary>
        private int _blastDestroyed;
        private int _blastSalvageSpawned;

        public int TakeBlastDestroyedCount()
        {
            int count = _blastDestroyed;
            _blastDestroyed = 0;
            return count;
        }

        public StructuralDamageService(ITileQueryService query, IConstructionService construction)
        {
            _query = query;
            _construction = construction;
        }

        public void BeginBlast()
        {
            _inBlast = true;
            _blastVisitorsIndexed = false;
            _blastLooseIndexed = false;
            _blastVisitors.Clear();
            _blastLooseDevices.Clear();
            if (_remaining == 0)
                _blastSalvageSpawned = 0;
        }

        public void EndBlast()
        {
            _inBlast = false;
            _blastVisitors.Clear();
            _blastLooseDevices.Clear();
            foreach (Vector3Int world in _blastNoticeOrder)
                NotifyTileStateChanged(world);

            _blastNotices.Clear();
            _blastNoticeOrder.Clear();
        }

        public bool TryGetIntegrity(TileCoord coord, out StructuralIntegrityStage stage, out float remaining, out float max)
        {
            stage = StructuralIntegrityStage.Intact;
            remaining = 0f;
            max = 0f;

            if (!TryGetStructural(coord, out PlacedTileObject placed))
                return false;

            max = StructuralIntegrityRules.ResolveMaxIntegrity(placed.tileObjectSO);
            EnsureInitialized(placed, max);
            stage = placed.IntegrityStage;
            remaining = placed.IntegrityRemaining;
            return true;
        }

        public bool TryApplyStructuralDamage(TileCoord coord, float force, StructuralDamageSource source,
            StructuralDamageKind kind = StructuralDamageKind.Blunt)
        {
            // A blast reaches the machines mounted on a wall as well as the wall. Hit them first: if the wall goes,
            // its mounts go with it. Direct hits find a mount by its own collider instead (BreakableDeviceResolver). A wall
            // already destroyed and waiting to come off takes its mounts with it then.
            if (source == StructuralDamageSource.Blast && force > 0f && !TurfAwaitsDemolition(coord))
                DamageMountedDevices(coord, force);

            if (force <= 0f)
                return false;

            StructuralHitResolver.CollectPieces(_query, coord, _pieces);
            if (source == StructuralDamageSource.Blast)
                FollowDraggedFurniture(coord);

            if (_pieces.Count == 0)
                return false;

            // A hit with no point lands on the first piece: the glass before its frame, Turf before FurnitureBase.
            if (source != StructuralDamageSource.Blast)
                return TryApplyStructuralDamage(_pieces[0], coord, force, source, kind);

            // A blast lands everywhere at once: the frame before its glass (the glass breaking swaps the tile, and the
            // frame's integrity then lives on the new one), then the grille or table under it.
            StructuralHitTarget[] pieces = _pieces.ToArray();
            bool applied = false;
            bool turfCleared = false;
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (StructuralHitTarget piece in pieces)
                {
                    bool turf = piece.Placed.Layer == TileLayer.Turf;
                    int order = piece.Piece == StructuralPiece.Frame ? 0 : turf ? 1 : 2;
                    if (order != pass || (turf && turfCleared))
                        continue;

                    // Dragged furniture comes off the map at the tile it is registered on, not where it stands.
                    TileCoord home = turf ? coord : DraggedFurniture.HomeTile(piece.Placed);
                    applied |= TryApplyStructuralDamage(piece, home, force, source, kind, out bool cleared);
                    turfCleared |= turf && cleared;
                }
            }

            return applied;
        }

        public bool TryApplyStructuralDamage(StructuralHitTarget target, TileCoord coord, float force,
            StructuralDamageSource source, StructuralDamageKind kind = StructuralDamageKind.Blunt) =>
            TryApplyStructuralDamage(target, coord, force, source, kind, out _);

        /// <param name="replaced">Whether the hit took <paramref name="target"/>'s object off the map (destroyed, or its glass broke).</param>
        private bool TryApplyStructuralDamage(StructuralHitTarget target, TileCoord coord, float force,
            StructuralDamageSource source, StructuralDamageKind kind, out bool replaced)
        {
            replaced = false;
            PlacedTileObject placed = target.Placed;
            if (force <= 0f || placed == null || (_pendingByPlaced.Count > 0 && PassesOverQueued(target)))
                return false;

            if (target.Piece == StructuralPiece.Frame && placed.TryGetComponent(out WindowFrameIntegrity frame))
                return ApplyToFrame(placed, frame, coord, force, source, kind, out replaced);

            float max = StructuralIntegrityRules.ResolveMaxIntegrity(placed.tileObjectSO);
            EnsureInitialized(placed, max);

            force = StructuralIntegrityRules.ResolveLandedForce(placed.tileObjectSO, force, source, kind);
            float remaining = Mathf.Max(0f, placed.IntegrityRemaining - force);
            StructuralIntegrityStage previous = placed.IntegrityStage;
            StructuralIntegrityStage stage = StructuralIntegrityRules.StageFromRemaining(remaining, max);

            if (stage == StructuralIntegrityStage.Destroyed)
            {
                replaced = true;
                if (target.Piece == StructuralPiece.Glass && TryBreakGlass(placed, coord, source, force))
                    return true;

                Destroy(placed, coord, source, force);
                return true;
            }

            placed.ServerSetIntegrity(remaining, stage);

            if (placed.Layer is TileLayer.Turf or TileLayer.Firelock && stage != previous && StructuralIntegrityRules.LeaksAtmosphere(stage))
            {
                Vector3 world = _query.TileToWorld(coord);
                // Atmos/vision refresh; Area still blocked by the wall until Destroyed.
                NotifyTileStateChanged(world);
            }

            return true;
        }

        /// <summary>A glazed window's frame: steel on its own pool. When it goes, the whole window goes with it.</summary>
        private bool ApplyToFrame(PlacedTileObject placed, WindowFrameIntegrity frame, TileCoord coord, float force,
            StructuralDamageSource source, StructuralDamageKind kind, out bool replaced)
        {
            replaced = false;
            float max = frame.MaxIntegrity;
            if (frame.Remaining < 0f)
                frame.ServerSet(max, StructuralIntegrityStage.Intact);

            force = StructuralIntegrityRules.ResolveLandedForce(frame.Resistance, force, source, kind);
            float remaining = Mathf.Max(0f, frame.Remaining - force);
            StructuralIntegrityStage stage = StructuralIntegrityRules.StageFromRemaining(remaining, max);
            frame.ServerSet(remaining, stage);
            if (stage != StructuralIntegrityStage.Destroyed)
                return true;

            replaced = true;
            Destroy(placed, coord, source, force);
            return true;
        }

        /// <summary>
        /// The glass of a glazed window broke and its frame stands: the tile becomes the empty frame
        /// (<see cref="WindowFrameIntegrity.EmptyFrame"/>), with the frame's integrity and the wall's setup (panelling)
        /// carried on. False when the frame can't be placed; the caller then clears the tile as before.
        /// </summary>
        private bool TryBreakGlass(PlacedTileObject placed, TileCoord coord, StructuralDamageSource source, float force)
        {
            if (!placed.TryGetComponent(out WindowFrameIntegrity frame) || frame.EmptyFrame == null || _construction == null)
                return false;

            if (source == StructuralDamageSource.Blast && TryDeferDemolition(placed, coord, force, DemolitionKind.Glass, source))
            {
                placed.ServerSetIntegrity(0f, StructuralIntegrityStage.Destroyed);
                CountDestroyed(coord, source, force, "glass");
                return true;
            }

            if (!BreakGlassNow(placed, coord, source, force))
                return false;

            CountDestroyed(coord, source, force, "glass");
            return true;
        }

        /// <summary>Swaps the glazed window for its empty frame; false when the frame can't be placed.</summary>
        private bool BreakGlassNow(PlacedTileObject placed, TileCoord coord, StructuralDamageSource source, float force)
        {
            if (!placed.TryGetComponent(out WindowFrameIntegrity frame) || frame.EmptyFrame == null || _construction == null)
                return false;

            TileObjectSo glassSo = placed.tileObjectSO;
            TileObjectSo next = frame.EmptyFrame;
            float frameMax = StructuralIntegrityRules.ResolveMaxIntegrity(next);
            float frameLeft = frame.Remaining < 0f ? frameMax : Mathf.Min(frame.Remaining, frameMax);
            SavedSetupEntry[] setup = ObjectSetup.Capture(placed.gameObject);
            Vector3 dropPosition = placed.transform.position;
            float dropYaw = placed.transform.eulerAngles.y;
            Vector3 breakPoint = dropPosition + Vector3.up;
            Vector3 world = _query.TileToWorld(coord);
            Direction direction = placed.Direction;

            placed.ServerSetIntegrity(0f, StructuralIntegrityStage.Destroyed);
            PlaceResult result = _construction.TryPlaceTile(next, world, direction, replaceExisting: true,
                skipBuildCheck: true, setup: setup);
            if (!result.Success)
            {
                Log.Warning(nameof(StructuralDamageService), "Glass broke at {coord} but its frame {frame} could not be placed",
                    Logs.Generic, coord, next.NameString);
                return false;
            }

            if (result.Instance != null && result.Instance.TryGetComponent(out PlacedTileObject empty))
                empty.ServerSetIntegrity(frameLeft, StructuralIntegrityRules.StageFromRemaining(frameLeft, frameMax));

            SpawnGlassBreakSalvage(glassSo, coord, dropPosition, dropYaw, source, force);

            if (SS3D.Core.SubSystems.TryGet(out TileSubSystem tiles) && tiles.IsServerInitialized)
                tiles.ServerNotifyStructuralImpact(breakPoint, Vector3.zero, StructuralMaterial.Glass, StructuralImpactCue.Break);

            // The frame lets air through: atmos and occupancy see the cell open.
            NotifyTileStateChanged(world);
            return true;
        }

        /// <summary>Destroyed: the object comes off its layer (or strips a steel wall to its girder), now or queued.</summary>
        private void Destroy(PlacedTileObject placed, TileCoord coord, StructuralDamageSource source, float force)
        {
            placed.ServerSetIntegrity(0f, StructuralIntegrityStage.Destroyed);
            CountDestroyed(coord, source, force, "structural tile");
            if (source != StructuralDamageSource.Blast || !TryDeferDemolition(placed, coord, force, DemolitionKind.Structure, source))
                RemoveDestroyed(placed, coord, source, force);
        }

        private void RemoveDestroyed(PlacedTileObject placed, TileCoord coord, StructuralDamageSource source, float force)
        {
            if (placed.Layer == TileLayer.FurnitureBase)
            {
                foreach (var container in placed.GetComponentsInChildren<SS3D.Systems.Inventory.Containers.AttachedContainer>(true))
                {
                    // A stored backpack's contents belong to the backpack, not to this casing.
                    if (container.GetComponentInParent<SS3D.Systems.Inventory.Items.Item>() == null)
                        container.ReleaseForDestruction();
                }
            }

            TileObjectSo so = placed.tileObjectSO;
            Vector3 dropPosition = placed.transform.position;
            float dropYaw = placed.transform.eulerAngles.y;
            StructuralMaterial material = StructuralMaterials.Resolve(so);
            Vector3 breakPoint = dropPosition + Vector3.up;
            placed.ServerSetIntegrity(0f, StructuralIntegrityStage.Destroyed);
            Vector3 world = _query.TileToWorld(coord);

            if (TryDowngradeWallToGirder(placed, so, coord, world, dropPosition, dropYaw, breakPoint, material, source, force))
                return;

            ClearResult clear = _construction.TryClearTile(world, placed.Layer, placed.Direction);
            if (!clear.Success)
            {
                Log.Warning(nameof(StructuralDamageService),
                    "Destroyed structural tile at {coord} but TryClearTile failed",
                    Logs.Generic, coord);
            }

            if (clear.Success)
                SpawnDestroyedSalvage(so, coord, dropPosition, dropYaw, source, force);

            if (clear.Success && SS3D.Core.SubSystems.TryGet(out TileSubSystem tiles) && tiles.IsServerInitialized)
                tiles.ServerNotifyStructuralImpact(breakPoint, Vector3.zero, material, StructuralImpactCue.Break);
        }

        /// <summary>
        /// /tg/station wall destruction: non-devastating hits strip a steel wall down to a <see cref="AssemblyNames.Girder"/>
        /// and drop its plating salvage, rather than leaving procedural rubble. Devastating blasts obliterate the girder too.
        /// </summary>
        private bool TryDowngradeWallToGirder(PlacedTileObject placed, TileObjectSo so, TileCoord coord, Vector3 world,
            Vector3 dropPosition, float dropYaw, Vector3 breakPoint, StructuralMaterial material,
            StructuralDamageSource source, float force)
        {
            if (_construction == null || !StructuralSalvageRules.ShouldDowngradeWallToGirder(so, source, force))
                return false;

            if (source == StructuralDamageSource.Blast && !HasSurvivingPlenum(coord))
                return false;

            if (!SS3D.Core.SubSystems.TryGet(out TileSubSystem tiles) || !tiles.IsServerInitialized
                || tiles.GetAsset(AssemblyNames.Girder) is not TileObjectSo girderSo)
            {
                return false;
            }

            PlaceResult result = _construction.TryPlaceTile(girderSo, world, placed.Direction, replaceExisting: true,
                skipBuildCheck: true);
            if (!result.Success)
                return false;

            SpawnWallDowngradeSalvage(so, coord, dropPosition, dropYaw, source, force);
            tiles.ServerNotifyStructuralImpact(breakPoint, Vector3.zero, material, StructuralImpactCue.Break);
            return true;
        }

        private void SpawnDestroyedSalvage(TileObjectSo so, TileCoord coord, Vector3 dropPosition, float dropYaw,
            StructuralDamageSource source, float force)
        {
            if (so == null || !CanSpawnSalvage(coord, source))
                return;

            _salvageDrops.Clear();
            if (!StructuralSalvageRules.TryGetDrops(so, source, force, _salvageDrops))
                return;

            SpawnSalvageDrops(dropPosition, dropYaw, source);
        }

        private void SpawnWallDowngradeSalvage(TileObjectSo so, TileCoord coord, Vector3 dropPosition, float dropYaw,
            StructuralDamageSource source, float force)
        {
            if (so == null || !CanSpawnSalvage(coord, source))
                return;

            _salvageDrops.Clear();
            if (!StructuralSalvageRules.TryGetWallDowngradeDrops(so, source, force, _salvageDrops))
                return;

            SpawnSalvageDrops(dropPosition, dropYaw, source);
        }

        private void SpawnGlassBreakSalvage(TileObjectSo so, TileCoord coord, Vector3 dropPosition, float dropYaw,
            StructuralDamageSource source, float force)
        {
            if (so == null || !CanSpawnSalvage(coord, source))
                return;

            _salvageDrops.Clear();
            if (!StructuralSalvageRules.TryGetGlassBreakDrops(so, source, force, _salvageDrops))
                return;

            SpawnSalvageDrops(dropPosition, dropYaw, source);
        }

        private bool HasSurvivingPlenum(TileCoord coord)
        {
            return _query != null
                && _query.TryGetOccupant(coord, TileLayer.Plenum, Direction.North, out _)
                && !PlenumAwaitsDemolition(coord);
        }

        private bool CanSpawnSalvage(TileCoord coord, StructuralDamageSource source)
        {
            if (source == StructuralDamageSource.Blast)
            {
                if (_blastSalvageSpawned >= MaxBlastSalvageSpawns || !HasSurvivingPlenum(coord))
                    return false;
            }

            return SS3D.Core.SubSystems.TryGet(out ItemSubSystem items) && items.IsServerInitialized;
        }

        private void SpawnSalvageDrops(Vector3 dropPosition, float dropYaw, StructuralDamageSource source)
        {
            bool isBlast = source == StructuralDamageSource.Blast;
            for (int i = 0; i < _salvageDrops.Count; i++)
            {
                if (isBlast && _blastSalvageSpawned >= MaxBlastSalvageSpawns)
                    break;

                StructuralSalvageDrop drop = _salvageDrops[i];
                Item spawned = AssemblyItemSpawner.SpawnDropped(
                    drop.AssetName,
                    drop.Count,
                    dropPosition,
                    dropYaw,
                    isLogged: !isBlast,
                    snapToSurface: !isBlast);
                if (isBlast && spawned != null)
                    _blastSalvageSpawned++;
            }
        }

        private void CountDestroyed(TileCoord coord, StructuralDamageSource source, float force, string what)
        {
            if (source == StructuralDamageSource.Blast)
            {
                _blastDestroyed++;
                return;
            }

            Log.Information(nameof(StructuralDamageService),
                "Structural Destroyed ({what}) at {coord} via {source} (force {force})",
                Logs.Generic, what, coord, source, force);
        }

        private bool TryGetStructural(TileCoord coord, out PlacedTileObject placed)
        {
            return StructuralIntegrityRules.TryGetTarget(_query, coord, out placed);
        }

        private static void EnsureInitialized(PlacedTileObject placed, float max)
        {
            if (placed.IntegrityRemaining < 0f)
                placed.ServerSetIntegrity(max, StructuralIntegrityStage.Intact);
        }

        private void NotifyTileStateChanged(Vector3 world)
        {
            if (_inBlast)
            {
                var tile = Vector3Int.RoundToInt(world);
                if (_blastNotices.Add(tile))
                    _blastNoticeOrder.Add(tile);
                return;
            }

            // Prefer TileSubSystem when registered (Play Mode); EditMode tests pass a map-backed notify via construction map.
            if (SS3D.Core.SubSystems.TryGet(out TileSubSystem tiles))
                tiles.NotifyTileStateChanged(world);
        }

        private static readonly TileLayer[] MountLayers = { TileLayer.WallMountHigh, TileLayer.WallMountLow };
        private static readonly Direction[] MountFacings = { Direction.North, Direction.East, Direction.South, Direction.West };

        private void DamageMountedDevices(TileCoord coord, float force)
        {
            if (_query == null)
                return;

            foreach (TileLayer layer in MountLayers)
            {
                foreach (Direction facing in MountFacings)
                {
                    if (_query.TryGetOccupant(coord, layer, facing, out ITileOccupant occupant)
                        && occupant is PlacedTileObject mount
                        && mount.TryGetComponent(out BreakableDevice device))
                    {
                        device.ServerApplyDamage(force, StructuralDamageSource.Blast);
                    }
                }
            }

            // A machine standing on the floor with its own casing (a gas canister) takes the blast there too.
            if (_query.TryGetOccupant(coord, TileLayer.FurnitureBase, Direction.North, out ITileOccupant standing)
                && standing is PlacedTileObject machine
                && !DraggedFurniture.IsAway(_query, machine)
                && machine.TryGetComponent(out BreakableDevice floorDevice))
            {
                floorDevice.ServerApplyDamage(force, StructuralDamageSource.Blast);
            }

            CollectVisitors(coord);
            foreach (PlacedTileObject visitor in _visitors)
            {
                if (visitor.TryGetComponent(out BreakableDevice visitingDevice))
                    visitingDevice.ServerApplyDamage(force, StructuralDamageSource.Blast);
            }

            DamageLooseDevices(coord, force);
        }

        private void DamageLooseDevices(TileCoord coord, float force)
        {
            IReadOnlyList<BreakableDevice> loose = BreakableDevice.ServerLooseDevices;
            if (loose.Count == 0)
                return;

            if (_inBlast)
            {
                if (!_blastLooseIndexed)
                {
                    IndexLooseDevices(coord.MapId);
                    _blastLooseIndexed = true;
                }

                if (!_blastLooseDevices.TryGetValue(coord, out List<BreakableDevice> devices))
                    return;

                for (int i = 0; i < devices.Count; i++)
                {
                    BreakableDevice device = devices[i];
                    if (device != null && !device.IsBroken)
                        device.ServerApplyDamage(force, StructuralDamageSource.Blast);
                }

                return;
            }

            for (int i = loose.Count - 1; i >= 0; i--)
            {
                BreakableDevice device = loose[i];
                if (device == null || device.IsBroken)
                    continue;

                if (_query.WorldToTile(ResolveDeviceWorldPosition(device), coord.MapId) == coord)
                    device.ServerApplyDamage(force, StructuralDamageSource.Blast);
            }
        }

        private void IndexLooseDevices(int mapId)
        {
            _blastLooseDevices.Clear();
            IReadOnlyList<BreakableDevice> loose = BreakableDevice.ServerLooseDevices;
            for (int i = 0; i < loose.Count; i++)
            {
                BreakableDevice device = loose[i];
                if (device == null || device.IsBroken)
                    continue;

                TileCoord tile = _query.WorldToTile(ResolveDeviceWorldPosition(device), mapId);
                if (!_blastLooseDevices.TryGetValue(tile, out List<BreakableDevice> list))
                    _blastLooseDevices[tile] = list = new List<BreakableDevice>(1);

                list.Add(device);
            }
        }

        private static Vector3 ResolveDeviceWorldPosition(BreakableDevice device)
        {
            if (device.TryGetComponent(out SS3D.Systems.Inventory.Items.Item item) && item.Container != null)
                return item.Container.transform.position;

            return device.transform.position;
        }

        /// <summary>Fills <see cref="_visitors"/> with the furniture dragged onto <paramref name="coord"/>.</summary>
        private void CollectVisitors(TileCoord coord)
        {
            _visitors.Clear();
            if (!_inBlast)
            {
                DraggedFurniture.CollectVisitors(_query, coord, _visitors);
                return;
            }

            if (!_blastVisitorsIndexed)
            {
                DraggedFurniture.IndexVisitors(_query, _blastVisitors);
                _blastVisitorsIndexed = true;
            }

            if (!_blastVisitors.TryGetValue(coord, out List<PlacedTileObject> visitors))
                return;

            // Without deferred demolition a visitor can come off the map earlier in the same blast.
            foreach (PlacedTileObject visitor in visitors)
            {
                if (visitor != null)
                    _visitors.Add(visitor);
            }
        }

        /// <summary>
        /// A blast hits furniture where it stands: <see cref="_pieces"/> loses what was dragged off this tile and gains
        /// what was dragged onto it.
        /// </summary>
        private void FollowDraggedFurniture(TileCoord coord)
        {
            _pieces.RemoveAll(piece => piece.Placed.Layer == TileLayer.FurnitureBase
                && DraggedFurniture.IsAway(_query, piece.Placed));
            CollectVisitors(coord);
            foreach (PlacedTileObject visitor in _visitors)
            {
                if (StructuralIntegrityRules.IsStructural(visitor))
                    _pieces.Add(new StructuralHitTarget(visitor, StructuralPiece.Whole));
            }
        }
    }
}
