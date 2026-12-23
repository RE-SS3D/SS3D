using SS3D.Data.AssetDatabases;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.MapEditor.Gases;
using SS3D.Systems.Tile.MapEditor.Liquids;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>What a <see cref="CellLanding"/> puts on the map: cells taken from it (a move), brought to it (a saved group), or both.</summary>
    internal sealed class LandingPlan
    {
        /// <summary>From <see cref="Source"/> to where it lands.</summary>
        public GridTurn Turn { get; set; }

        /// <summary>The cells on the map that are emptied and carried along.</summary>
        public HashSet<Vector2Int> Source { get; } = new();

        /// <summary>The objects standing on <see cref="Source"/>, as they stand.</summary>
        public List<LandingTile> Movers { get; } = new();

        /// <summary>The cells that are replaced. The footprints of what lands are added to it.</summary>
        public HashSet<Vector2Int> Destination { get; } = new();

        /// <summary>What is brought to the map, already where it lands.</summary>
        public List<LandingTile> Tiles { get; } = new();
        public List<ItemRecord> Items { get; } = new();
        public Dictionary<Vector2Int, CellState> Decor { get; } = new();
        public List<SpawnPointRecord> SpawnPoints { get; } = new();
        public List<GasMarkerRecord> GasMarkers { get; } = new();

        /// <summary>Off for a sandbox builder: spawn points neither move nor are replaced.</summary>
        public bool TouchesSpawnPoints { get; set; } = true;
    }

    /// <summary>
    /// Puts a set of cells down over what is on the map, and takes it off again: the shared half of
    /// <see cref="MoveCellsCommand"/> and <see cref="PlaceTileGroupCommand"/>. What stood on the destination is deleted,
    /// except where a wall or door lands on a wall or door: that cell is a wall two rooms share, so it ends with one wall
    /// and keeps what belongs to the other room (its wall mounts and panels, and the pipes and cables running through).
    /// <para>
    /// Everything is placed without the build check: it stood together before, and the check would refuse a wall whose
    /// floor is still on its way. That skips the "someone is standing there" check too, so
    /// <see cref="BodyInTheWay"/> has to be asked first: a wall landing on a body would push it into the next room.
    /// </para>
    /// </summary>
    internal sealed class CellLanding
    {
        // What the edit took off the map (the movers and what they replaced, cascades included): undo puts it back.
        private readonly List<RemovedTileRecord> _removed = new();
        // What landed, to take off again on undo.
        private readonly List<RemovedTileRecord> _placed = new();
        private readonly List<ItemRecord> _itemsTaken = new();
        private readonly List<ItemRecord> _itemsLanded = new();
        private readonly List<ItemRecord> _itemsReplaced = new();
        private readonly Dictionary<Vector2Int, CellState> _cellsBefore = new();
        // The markers on every touched cell before the edit.
        private readonly List<SpawnPointRecord> _spawnPointsBefore = new();
        private readonly List<GasMarkerRecord> _gasMarkersBefore = new();
        private readonly List<MapEditorLiquidBall> _liquidsBefore = new();
        private readonly List<MapEditorGasCloud> _gasCloudsBefore = new();
        private bool _touchedSpawnPoints;
        private bool _changedSpawnPoints;

        /// <summary>
        /// Whether the last <see cref="Run"/> changed the map. Anything it took off counts, not only what landed: empty
        /// cells moved onto a marker, an item or a decal wipe it, and that must be an undo step or it is lost for good.
        /// </summary>
        public bool Changed { get; private set; }

        /// <summary>Whether a wall or a door in <paramref name="plan"/> would land, on any cell of its footprint, on a player's body.</summary>
        public static bool BodyInTheWay(MapEditorCommandContext ctx, LandingPlan plan)
        {
            foreach (LandingTile tile in LandingTiles(plan))
            {
                if (!BuildChecker.IsSolidTurf(tile.Tile))
                    continue;

                foreach (Vector2Int offset in tile.Tile.GetGridOffsetList(tile.Direction))
                {
                    if (ctx.Map.IsBodyInCell(CellContents.WorldOf(tile.Cell + offset)))
                        return true;
                }
            }

            return false;
        }

        public void Run(MapEditorCommandContext ctx, LandingPlan plan)
        {
            Reset();
            List<LandingTile> landing = LandingTiles(plan);

            // Under every multi-cell object, its whole footprint is cleared, even where it reaches past the cells.
            foreach (LandingTile tile in landing)
            {
                if (!tile.Tile.IsMultiTile)
                    continue;

                foreach (Vector2Int offset in tile.Tile.GetGridOffsetList(tile.Direction))
                    plan.Destination.Add(tile.Cell + offset);
            }

            HashSet<Vector2Int> touched = new(plan.Source);
            touched.UnionWith(plan.Destination);

            // Decals and paint need a floor under them, so they come off before the floor does.
            CellContents.ResetDecor(ctx, touched, _cellsBefore);

            _touchedSpawnPoints = plan.TouchesSpawnPoints;
            List<SpawnPointRecord> spawnPoints = _touchedSpawnPoints ? CellMarkers.SpawnPointsIn(ctx, plan.Source) : new();
            List<GasMarkerRecord> gasMarkers = CellMarkers.GasMarkersIn(ctx, plan.Source);
            List<MapEditorLiquidBall> liquids = CellMarkers.LiquidsIn(plan.Source);
            List<MapEditorGasCloud> gasClouds = CellMarkers.GasCloudsIn(plan.Source);
            if (_touchedSpawnPoints)
                _spawnPointsBefore.AddRange(CellMarkers.SpawnPointsIn(ctx, touched));
            _changedSpawnPoints = _touchedSpawnPoints && (_spawnPointsBefore.Count > 0 || plan.SpawnPoints.Count > 0);
            _gasMarkersBefore.AddRange(CellMarkers.GasMarkersIn(ctx, touched));
            _liquidsBefore.AddRange(CellMarkers.LiquidsIn(touched));
            _gasCloudsBefore.AddRange(CellMarkers.GasCloudsIn(touched));

            // Items: the movers off first, then whatever lay in the way.
            CellContents.ClearItems(ctx, CellContents.ItemsIn(ctx, plan.Source), _itemsTaken);
            CellContents.ClearItems(ctx, CellContents.ItemsIn(ctx, plan.Destination), _itemsReplaced);

            DisplacedTiles.Capture(ctx, _removed, () => PlaceTiles(ctx, plan, landing));

            foreach (ItemRecord item in _itemsTaken)
                PlaceItem(ctx, item.Turned(plan.Turn));
            foreach (ItemRecord item in plan.Items)
                PlaceItem(ctx, item);

            foreach (Vector2Int cell in plan.Source)
            {
                if (_cellsBefore.TryGetValue(cell, out CellState state) && !state.IsEmpty)
                    CellContents.SetDecor(ctx, plan.Turn.Cell(cell), new CellState(state.Decal, plan.Turn.Paint(state.Paint)));
            }

            foreach (KeyValuePair<Vector2Int, CellState> decor in plan.Decor)
                CellContents.SetDecor(ctx, decor.Key, decor.Value);

            // The markers on the landing cells are replaced, the ones on the moved cells land there.
            CellMarkers.Remove(ctx, _spawnPointsBefore, _gasMarkersBefore);
            CellMarkers.Place(ctx, spawnPoints, gasMarkers, plan.Turn);
            CellMarkers.Place(ctx, _touchedSpawnPoints ? plan.SpawnPoints : new(), plan.GasMarkers, default);
            CellMarkers.RemoveLiquids(_liquidsBefore);
            CellMarkers.PlaceLiquids(liquids, plan.Turn);
            CellMarkers.RemoveGasClouds(_gasCloudsBefore);
            CellMarkers.PlaceGasClouds(gasClouds, plan.Turn);

            Changed = _placed.Count > 0 || _removed.Count > 0
                      || _itemsTaken.Count > 0 || _itemsLanded.Count > 0 || _itemsReplaced.Count > 0
                      || _spawnPointsBefore.Count > 0 || _gasMarkersBefore.Count > 0 || _liquidsBefore.Count > 0
                      || _gasCloudsBefore.Count > 0 || plan.GasMarkers.Count > 0 || _changedSpawnPoints || HasDecor(_cellsBefore);
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            // Decals need a floor under them, so they go while the landed floor still stands. Every touched cell is
            // emptied, not only the ones that held decor before: the destination got a copy.
            CellContents.ClearDecor(ctx, _cellsBefore.Keys);

            foreach (ItemRecord item in _itemsLanded)
                ctx.Construction.TryClearItem(item.Position, item.Item);

            // Clearing a landed wall takes the mounts the other room kept on it, so what goes with it is written down too.
            List<RemovedTileRecord> swept = new();
            DisplacedTiles.Capture(ctx, swept, () =>
            {
                _placed.Sort((a, b) => b.Tile.layer.CompareTo(a.Tile.layer));
                foreach (RemovedTileRecord placed in _placed)
                    ctx.Construction.TryClearTile(placed.Origin, placed.Tile.layer, placed.Direction);
            });
            swept.RemoveAll(_placed.Contains);

            // The movers go back where they stood, and what they replaced comes back with them.
            swept.AddRange(_removed);
            DisplacedTiles.Restore(ctx, swept);

            foreach (ItemRecord item in _itemsTaken)
                ctx.Construction.TryPlaceItem(item.Item, item.Position, item.Rotation, setup: item.Setup);
            foreach (ItemRecord item in _itemsReplaced)
                ctx.Construction.TryPlaceItem(item.Item, item.Position, item.Rotation, setup: item.Setup);

            foreach (KeyValuePair<Vector2Int, CellState> before in _cellsBefore)
            {
                if (!before.Value.IsEmpty)
                    CellContents.SetDecor(ctx, before.Key, before.Value);
            }

            // Whatever markers stand on the touched cells now are the landed ones and the survivors: the cells get
            // back exactly what they held.
            HashSet<Vector2Int> touched = new(_cellsBefore.Keys);
            CellMarkers.Remove(ctx, _touchedSpawnPoints ? CellMarkers.SpawnPointsIn(ctx, touched) : new(), CellMarkers.GasMarkersIn(ctx, touched));
            CellMarkers.Place(ctx, _spawnPointsBefore, _gasMarkersBefore, default);
            CellMarkers.RemoveLiquids(CellMarkers.LiquidsIn(touched));
            CellMarkers.PlaceLiquids(_liquidsBefore, default);
            CellMarkers.RemoveGasClouds(CellMarkers.GasCloudsIn(touched));
            CellMarkers.PlaceGasClouds(_gasCloudsBefore, default);
        }

        /// <summary>Tells the host what to sync and redraw, once the command is done with the map.</summary>
        public void Notify(MapEditorCommandContext ctx)
        {
            ctx.NotifyFloorDecalsChanged();
            if (_changedSpawnPoints)
                ctx.NotifySpawnPointsChanged();
        }

        private static List<LandingTile> LandingTiles(LandingPlan plan)
        {
            List<LandingTile> landing = new(plan.Movers.Count + plan.Tiles.Count);
            foreach (LandingTile mover in plan.Movers)
                landing.Add(mover.Turned(plan.Turn));
            landing.AddRange(plan.Tiles);
            return landing;
        }

        private void PlaceTiles(MapEditorCommandContext ctx, LandingPlan plan, List<LandingTile> landing)
        {
            // Top layer first, so a clear never cascades into something that is leaving anyway.
            plan.Movers.Sort((a, b) => b.Tile.layer.CompareTo(a.Tile.layer));
            foreach (LandingTile mover in plan.Movers)
                ctx.Construction.TryClearTile(mover.Origin, mover.Tile.layer, mover.Direction);

            // Read once the movers are gone: a room moved by a tile or two must not take its own old wall for a neighbour's.
            HashSet<Vector2Int> shared = SharedWalls(ctx, landing);
            HashSet<Vector2Int> cleared = new(plan.Destination);
            cleared.ExceptWith(shared);
            CellContents.ClearOccupants(ctx, cleared);
            CellContents.ClearOccupants(ctx, shared, layer => !StaysInSharedWall(layer));

            // Bottom layer first: a plenum before its turf, a wall before its mounts.
            landing.Sort((a, b) => a.Tile.layer.CompareTo(b.Tile.layer));
            foreach (LandingTile tile in landing)
                PlaceTile(ctx, tile, shared.Contains(tile.Cell));
        }

        /// <summary>The cells where a wall or door lands on a wall or door that was there.</summary>
        private static HashSet<Vector2Int> SharedWalls(MapEditorCommandContext ctx, List<LandingTile> landing)
        {
            HashSet<Vector2Int> shared = new();
            foreach (LandingTile tile in landing)
            {
                if (BuildChecker.IsSolidTurf(tile.Tile) && !tile.Tile.IsMultiTile
                    && TryGetStanding(ctx, tile.Cell, TileLayer.Turf, tile.Direction, out PlacedTileObject standing)
                    && BuildChecker.IsSolidTurf(standing.tileObjectSO) && !standing.tileObjectSO.IsMultiTile)
                    shared.Add(tile.Cell);
            }

            return shared;
        }

        /// <summary>Furniture and firelocks in the old cell (a grille, a door's firelock) belong to its old wall or door; the rest is shared.</summary>
        private static bool StaysInSharedWall(TileLayer layer) =>
            layer is not (TileLayer.FurnitureBase or TileLayer.FurnitureTop or TileLayer.Firelock);

        private void PlaceTile(MapEditorCommandContext ctx, LandingTile tile, bool shared)
        {
            SavedSetupEntry[] setup = tile.Setup;
            if (shared && TryGetStanding(ctx, tile.Cell, tile.Tile.layer, tile.Direction, out PlacedTileObject standing))
            {
                SavedSetupEntry[] there = ObjectSetup.Capture(standing.gameObject);
                setup = TileSetups.Merge(tile.Tile, there, setup);

                // Already there: the same wall, plenum, pipe or cable is not built twice.
                if (standing.tileObjectSO == tile.Tile && (LooksTheSameTurned(tile.Tile) || standing.Direction == tile.Direction)
                    && ObjectSetup.SameSetup(there, setup))
                    return;
            }

            if (ctx.Construction.TryPlaceTile(tile.Tile, tile.Origin, tile.Direction, replaceExisting: shared,
                    skipBuildCheck: true, setup, tile.Yaw).Success)
                _placed.Add(new RemovedTileRecord(tile.Tile, tile.Origin, tile.Direction));
        }

        /// <summary>A wall takes its shape from its neighbours and a plenum has none, so neither's facing matters.</summary>
        private static bool LooksTheSameTurned(TileObjectSo tile) =>
            tile.layer == TileLayer.Plenum || (tile.layer == TileLayer.Turf && tile.genericType == TileObjectGenericType.Wall);

        private static bool TryGetStanding(MapEditorCommandContext ctx, Vector2Int cell, TileLayer layer, Direction direction,
            out PlacedTileObject standing)
        {
            standing = null;
            return ctx.Map.TryGetTileLocation(layer, CellContents.WorldOf(cell), out ITileLocation location)
                && location.TryGetPlacedObject(out standing, direction)
                && standing != null && standing.tileObjectSO != null;
        }

        private void PlaceItem(MapEditorCommandContext ctx, ItemRecord item)
        {
            if (ctx.Construction.TryPlaceItem(item.Item, item.Position, item.Rotation, setup: item.Setup).Success)
                _itemsLanded.Add(item);
        }

        private static bool HasDecor(Dictionary<Vector2Int, CellState> cells)
        {
            foreach (CellState state in cells.Values)
            {
                if (!state.IsEmpty)
                    return true;
            }

            return false;
        }

        private void Reset()
        {
            Changed = false;
            _removed.Clear();
            _placed.Clear();
            _itemsTaken.Clear();
            _itemsLanded.Clear();
            _itemsReplaced.Clear();
            _cellsBefore.Clear();
            _spawnPointsBefore.Clear();
            _gasMarkersBefore.Clear();
            _liquidsBefore.Clear();
            _gasCloudsBefore.Clear();
        }
    }
}
