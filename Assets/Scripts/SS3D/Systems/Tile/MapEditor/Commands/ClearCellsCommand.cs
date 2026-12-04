using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// Empties a set of grid cells: every tile layer down to space, the items lying there, and the floor decals and paint
    /// (the select tool's Delete). A multi-cell object goes when any of its cells is in the set. One undo puts it all back.
    /// </summary>
    public sealed class ClearCellsCommand : IMapEditorCommand, IReportsChange
    {
        private readonly Vector3[] _cells;
        private readonly List<RemovedTileRecord> _removed = new();
        private readonly List<ItemRecord> _items = new();
        private readonly Dictionary<Vector2Int, CellState> _cellsBefore = new();

        /// <param name="cells">The cells to empty (their grid centres).</param>
        public ClearCellsCommand(Vector3[] cells)
        {
            _cells = cells ?? Array.Empty<Vector3>();
        }

        public bool Changed { get; private set; }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.ClearCells,
                Cells = _cells,
                Position = _cells.Length > 0 ? _cells[0] : Vector3.zero,
                PreviousPosition = _cells.Length > 0 ? _cells[0] : Vector3.zero,
            };

        public void Apply(MapEditorCommandContext ctx)
        {
            Changed = false;
            _removed.Clear();
            _items.Clear();
            _cellsBefore.Clear();
            if (ctx.Map == null || ctx.Construction == null || _cells.Length == 0)
                return;

            HashSet<Vector2Int> cells = new();
            foreach (Vector3 cell in _cells)
                cells.Add(CellContents.CellOf(cell));

            // Decals and paint need a floor under them, so they come off before the floor does.
            CellContents.ResetDecor(ctx, cells, _cellsBefore);
            CellContents.ClearItems(ctx, CellContents.ItemsIn(ctx, cells), _items);
            DisplacedTiles.Capture(ctx, _removed, () => CellContents.ClearOccupants(ctx, cells));

            ctx.NotifyFloorDecalsChanged();
            bool decor = false;
            foreach (CellState state in _cellsBefore.Values)
                decor |= !state.IsEmpty;

            Changed = _removed.Count > 0 || _items.Count > 0 || decor;
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (!Changed || ctx.Map == null || ctx.Construction == null)
                return;

            DisplacedTiles.Restore(ctx, _removed);
            foreach (ItemRecord item in _items)
                ctx.Construction.TryPlaceItem(item.Item, item.Position, item.Rotation, setup: item.Setup);

            foreach (KeyValuePair<Vector2Int, CellState> before in _cellsBefore)
            {
                if (!before.Value.IsEmpty)
                    CellContents.SetDecor(ctx, before.Key, before.Value);
            }

            ctx.NotifyFloorDecalsChanged();
        }
    }
}
