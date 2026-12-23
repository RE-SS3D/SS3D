using SS3D.Data.AssetDatabases;
using SS3D.Systems.Tile.FloorVisuals;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>An item lying in a cell, with what it takes to put it back as it was.</summary>
    internal readonly struct ItemRecord
    {
        public ItemRecord(ItemObjectSo item, Vector3 position, Quaternion rotation, SavedSetupEntry[] setup)
        {
            Item = item;
            Position = position;
            Rotation = rotation;
            Setup = setup;
        }

        public ItemObjectSo Item { get; }
        public Vector3 Position { get; }
        public Quaternion Rotation { get; }
        public SavedSetupEntry[] Setup { get; }

        public ItemRecord WithSetup(SavedSetupEntry[] setup) => new(Item, Position, Rotation, setup);
        public ItemRecord Turned(GridTurn turn) => new(Item, turn.Position(Position), turn.Rotation(Rotation), Setup);
    }

    /// <summary>A cell's floor decal and floor paint.</summary>
    internal readonly struct CellState
    {
        public CellState(ushort decal, ushort paint)
        {
            Decal = decal;
            Paint = paint;
        }

        public ushort Decal { get; }
        public ushort Paint { get; }
        public bool IsEmpty => Decal == 0 && Paint == 0;
    }

    /// <summary>
    /// What stands on a set of grid cells and how to take it off: the editor's range commands (<see cref="MoveCellsCommand"/>,
    /// <see cref="BuildRoomCommand"/>) clear and restore cells with these.
    /// </summary>
    internal static class CellContents
    {
        public static Vector2Int CellOf(Vector3 position) =>
            new(Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z));

        public static Vector3 WorldOf(Vector2Int cell) => new(cell.x, 0f, cell.y);

        /// <summary>Every object standing in <paramref name="cells"/>, once each (a multi-cell object appears in every cell it covers).</summary>
        public static List<PlacedTileObject> OccupantsOf(MapEditorCommandContext ctx, IEnumerable<Vector2Int> cells)
        {
            List<PlacedTileObject> found = new();
            HashSet<PlacedTileObject> seen = new();
            foreach (Vector2Int cell in cells)
            {
                if (!ctx.Map.TryGetTileLocations(WorldOf(cell), out ITileLocation[] locations))
                    continue;

                foreach (ITileLocation location in locations)
                {
                    if (location == null)
                        continue;

                    foreach (PlacedTileObject placed in location.GetAllPlacedObject())
                    {
                        if (placed != null && placed.tileObjectSO != null && seen.Add(placed))
                            found.Add(placed);
                    }
                }
            }

            return found;
        }

        /// <summary>Clears what stands in <paramref name="cells"/> on the layers <paramref name="include"/> accepts (all when null), top layer first.</summary>
        public static void ClearOccupants(MapEditorCommandContext ctx, IEnumerable<Vector2Int> cells, Func<TileLayer, bool> include = null)
        {
            List<PlacedTileObject> occupants = OccupantsOf(ctx, cells);
            occupants.Sort((a, b) => b.tileObjectSO.layer.CompareTo(a.tileObjectSO.layer));
            foreach (PlacedTileObject placed in occupants)
            {
                // One a lower clear cascaded away is already gone.
                if (placed == null || placed.tileObjectSO == null || (include != null && !include(placed.tileObjectSO.layer)))
                    continue;

                ctx.Construction.TryClearTile(
                    new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y), placed.tileObjectSO.layer, placed.Direction);
            }
        }

        /// <summary>The items lying over <paramref name="cells"/>.</summary>
        public static List<ItemRecord> ItemsIn(MapEditorCommandContext ctx, HashSet<Vector2Int> cells)
        {
            List<ItemRecord> items = new();
            foreach (PlacedItemObject placed in ctx.Map.PlacedItems)
            {
                if (placed == null || !cells.Contains(CellOf(placed.transform.position)))
                    continue;

                if (ctx.ResolveAsset(placed.NameString) is ItemObjectSo item)
                    items.Add(new ItemRecord(item, placed.transform.position, placed.transform.rotation, null));
            }

            return items;
        }

        /// <summary>Takes each item off the map, adding the ones that went (with their setup) to <paramref name="removed"/>.</summary>
        public static void ClearItems(MapEditorCommandContext ctx, List<ItemRecord> items, List<ItemRecord> removed)
        {
            foreach (ItemRecord item in items)
            {
                ClearResult cleared = ctx.Construction.TryClearItem(item.Position, item.Item);
                if (cleared.Success)
                    removed.Add(item.WithSetup(cleared.Setup));
            }
        }

        /// <summary>Remembers each cell's decal and paint in <paramref name="before"/> on the first call, then empties them.</summary>
        public static void ResetDecor(MapEditorCommandContext ctx, IEnumerable<Vector2Int> cells, Dictionary<Vector2Int, CellState> before)
        {
            foreach (Vector2Int cell in cells)
            {
                Vector3 world = WorldOf(cell);
                if (!before.ContainsKey(cell))
                {
                    ctx.Map.TryGetFloorDecalId(world, out ushort decal);
                    ctx.Map.TryGetFloorPaint(world, out ushort paint);
                    before[cell] = new CellState(decal, paint);
                }

                if (!before[cell].IsEmpty)
                    SetDecor(ctx, cell, default);
            }
        }

        /// <summary>Empties each cell's decal and paint, whatever is there now (an undo cannot trust what the cell held before).</summary>
        public static void ClearDecor(MapEditorCommandContext ctx, IEnumerable<Vector2Int> cells)
        {
            foreach (Vector2Int cell in cells)
                SetDecor(ctx, cell, default);
        }

        public static void SetDecor(MapEditorCommandContext ctx, Vector2Int cell, CellState state)
        {
            Vector3 world = WorldOf(cell);
            ctx.Map.TrySetFloorDecal(world, state.Decal);
            ctx.Map.TrySetFloorPaint(world, state.Paint);
        }
    }
}
