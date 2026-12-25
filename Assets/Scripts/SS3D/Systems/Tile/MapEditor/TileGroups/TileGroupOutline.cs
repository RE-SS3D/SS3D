using SS3D.Systems.Tile.MapEditor.Commands;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>
    /// Server: which of a dragged box's cells a template takes, what stands on each, and the doors a shuttle could dock by.
    /// A room takes the whole box. A shuttle takes its hull and what is inside: the open space round it is left out, so a
    /// placed one clears nothing beside it.
    /// </summary>
    internal sealed class TileGroupOutline
    {
        private static readonly (Vector2Int Step, Direction Way)[] Sides =
        {
            (Vector2Int.up, Direction.North), (Vector2Int.right, Direction.East),
            (Vector2Int.down, Direction.South), (Vector2Int.left, Direction.West),
        };

        private readonly Dictionary<Vector2Int, TileGroupCellKind> _kinds = new();
        private readonly List<TileGroupDock> _doors = new();

        /// <summary>What stands on each cell taken, by its place on the map.</summary>
        public IReadOnlyDictionary<Vector2Int, TileGroupCellKind> Kinds => _kinds;

        /// <summary>A shuttle's doors that lead outside, by their place on the map; a door two tiles wide counts once.</summary>
        public IReadOnlyList<TileGroupDock> Doors => _doors;

        public Vector2Int Corner { get; private set; }
        public Vector2Int Size { get; private set; }
        public int Seats { get; private set; }

        /// <summary>Reads the box; null, with the reason, when there is nothing there a template could be made of.</summary>
        public static TileGroupOutline Read(MapEditorCommandContext ctx, IReadOnlyCollection<Vector2Int> cells, TileGroupUse use, out string refusal)
        {
            refusal = null;
            HashSet<Vector2Int> selected = new(cells);
            if (ctx?.Map == null || selected.Count == 0)
            {
                refusal = "Drag a box over the tiles to save first.";
                return null;
            }

            TileGroupOutline outline = new();
            foreach (Vector2Int cell in selected)
                outline._kinds[cell] = TileGroup.KindAt(ctx.Map, cell);
            foreach (PlacedItemObject item in ctx.Map.PlacedItems)
            {
                if (item != null && outline._kinds.TryGetValue(CellContents.CellOf(item.transform.position), out TileGroupCellKind under)
                    && under == TileGroupCellKind.Empty)
                    outline._kinds[CellContents.CellOf(item.transform.position)] = TileGroupCellKind.Floor;
            }

            if (outline._kinds.Values.All(kind => kind == TileGroupCellKind.Empty))
            {
                refusal = "There is nothing on those tiles to save.";
                return null;
            }

            if (use == TileGroupUse.Shuttle)
            {
                outline.LeaveOutsideOut();
                outline.FindDoors(ctx);
            }

            outline.Corner = outline._kinds.Keys.Aggregate(Vector2Int.Min);
            outline.Size = outline._kinds.Keys.Aggregate(Vector2Int.Max) - outline.Corner + Vector2Int.one;
            if (outline.Size.x > TileGroupCapture.MaxSide || outline.Size.y > TileGroupCapture.MaxSide)
            {
                refusal = $"That selection is too spread out to save ({TileGroupCapture.MaxSide} tiles across at most).";
                return null;
            }

            outline.Seats = CellContents.OccupantsOf(ctx, outline._kinds.Keys).Sum(TileGroup.SeatsOn);
            return outline;
        }

        /// <summary>Drops the empty cells open space reaches from the box's edge.</summary>
        private void LeaveOutsideOut()
        {
            Queue<Vector2Int> open = new(_kinds.Keys.Where(cell =>
                _kinds[cell] == TileGroupCellKind.Empty && Sides.Any(side => !_kinds.ContainsKey(cell + side.Step))).ToArray());
            while (open.Count > 0)
            {
                Vector2Int cell = open.Dequeue();
                if (!_kinds.TryGetValue(cell, out TileGroupCellKind kind) || kind != TileGroupCellKind.Empty)
                    continue;

                _kinds.Remove(cell);
                foreach ((Vector2Int step, _) in Sides)
                    open.Enqueue(cell + step);
            }
        }

        /// <summary>A door leads outside when the shuttle ends on one side of it and carries on, not with a wall, on the other.</summary>
        private void FindDoors(MapEditorCommandContext ctx)
        {
            HashSet<PlacedTileObject> seen = new();
            foreach (Vector2Int cell in _kinds.Keys.Where(cell => _kinds[cell] == TileGroupCellKind.Door).OrderBy(cell => cell.y).ThenBy(cell => cell.x))
            {
                foreach ((Vector2Int step, Direction way) in Sides)
                {
                    if (_kinds.ContainsKey(cell + step) || !_kinds.TryGetValue(cell - step, out TileGroupCellKind inside)
                        || inside is TileGroupCellKind.Wall or TileGroupCellKind.Window)
                        continue;

                    if (!ctx.Map.TryGetTileLocation(TileLayer.Turf, CellContents.WorldOf(cell), out ITileLocation turf)
                        || !turf.TryGetPlacedObject(out PlacedTileObject door) || seen.Add(door))
                        _doors.Add(new TileGroupDock { cell = cell, outward = way });
                    break;
                }
            }
        }
    }
}
