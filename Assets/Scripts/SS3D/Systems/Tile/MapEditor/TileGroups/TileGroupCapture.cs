using SS3D.Data.Persistence;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile.FloorVisuals;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.SpawnPoints;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>Server: reads a selection of cells off the map into a <see cref="TileGroup"/>.</summary>
    public static class TileGroupCapture
    {
        /// <summary>The most cells a group may reach along one side; a selection of scattered cells could span the map.</summary>
        public const int MaxSide = 128;

        /// <summary>The group standing on <paramref name="cells"/>; null, with the reason, when it can't be saved.</summary>
        public static TileGroup Capture(MapEditorCommandContext ctx, IReadOnlyCollection<Vector2Int> cells, string name, out string refusal)
        {
            refusal = null;
            HashSet<Vector2Int> selected = new(cells);
            if (ctx?.Map == null || selected.Count == 0)
            {
                refusal = "Select the tiles to save first.";
                return null;
            }

            Vector2Int corner = selected.Aggregate(Vector2Int.Min);
            Vector2Int size = selected.Aggregate(Vector2Int.Max) - corner + Vector2Int.one;
            if (size.x > MaxSide || size.y > MaxSide)
            {
                refusal = $"That selection is too spread out to save ({MaxSide} tiles across at most).";
                return null;
            }

            List<SavedPlacedTileObject> tiles = new();
            foreach (PlacedTileObject placed in CellContents.OccupantsOf(ctx, selected))
            {
                tiles.Add(new SavedPlacedTileObject
                {
                    id = SavedAssetLookup.IdOf(placed.tileObjectSO),
                    tileObjectSOName = placed.NameString,
                    origin = placed.WorldOrigin - corner,
                    dir = placed.Direction,
                    setup = ObjectSetup.Capture(placed.gameObject),
                    yaw = placed.YawOffset,
                });
            }

            GridTurn toGroup = GridTurn.By(-corner);
            HashSet<Vector2Int> withItems = new();
            List<SavedPlacedItemObject> items = new();
            foreach (PlacedItemObject placed in ctx.Map.PlacedItems)
            {
                if (placed == null || !selected.Contains(CellContents.CellOf(placed.transform.position)))
                    continue;

                withItems.Add(CellContents.CellOf(placed.transform.position));
                items.Add(new SavedPlacedItemObject
                {
                    id = SavedAssetLookup.IdOf(ctx.ResolveAsset(placed.NameString)),
                    itemName = placed.NameString,
                    worldPosition = toGroup.Position(placed.transform.position),
                    rotation = placed.transform.rotation,
                    setup = ObjectSetup.Capture(placed.gameObject),
                });
            }

            List<TileGroupCell> saved = new();
            foreach (Vector2Int cell in selected)
            {
                TileGroupCellKind kind = TileGroup.KindAt(ctx.Map, cell);
                if (kind == TileGroupCellKind.Empty && withItems.Contains(cell))
                    kind = TileGroupCellKind.Floor;

                ctx.Map.TryGetFloorDecalId(CellContents.WorldOf(cell), out ushort decal);
                ctx.Map.TryGetFloorPaint(CellContents.WorldOf(cell), out ushort paint);
                saved.Add(new TileGroupCell { cell = cell - corner, kind = kind, decal = decal, paint = paint });
            }

            if (saved.TrueForAll(cell => cell.kind == TileGroupCellKind.Empty))
            {
                refusal = "There is nothing on those tiles to save.";
                return null;
            }

            return new TileGroup
            {
                name = name,
                size = size,
                cells = saved.ToArray(),
                tiles = tiles.ToArray(),
                items = items.ToArray(),
                spawnPoints = CellMarkers.SpawnPointsIn(ctx, selected)
                    .Where(record => !PatrolBeaconRoute.IsBeacon(record))
                    .Select(record => CellMarkers.Turned(record, toGroup))
                    .ToArray(),
                gasMarkers = new SavedGasMarkerChunkPayload
                {
                    records = CellMarkers.GasMarkersIn(ctx, selected).Select(record => CellMarkers.Turned(record, toGroup)).ToArray(),
                    gasIds = GasMarkerPersistenceContributor.CurrentGasIds()?.ToArray(),
                },
            };
        }
    }
}
