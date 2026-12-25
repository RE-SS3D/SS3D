using SS3D.Data.AssetDatabases;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// The room tool's drawing: everything standing on the rectangle above the subfloor goes (walls, doors, windows, floors,
    /// wall mounts, furniture, items, floor decals and paint), then walls go up on its border and floor over its inside.
    /// One undo takes the room away and puts all of that back.
    /// <para>
    /// The subfloor stays: the plenum under the room and the wires, pipes and disposals that run beneath it. The checks
    /// for each wall and floor run as it is built, against the cleared map, so nothing that stood there can block it.
    /// </para>
    /// </summary>
    public sealed class BuildRoomCommand : IMapEditorCommand, IReportsChange, IToastsResult
    {
        private static readonly HashSet<TileLayer> ClearedLayers = new()
        {
            TileLayer.Turf,
            TileLayer.WallMountHigh,
            TileLayer.WallMountLow,
            TileLayer.FurnitureBase,
            TileLayer.FurnitureTop,
            TileLayer.Firelock,
            TileLayer.GlassPane,
        };

        private readonly Vector3 _corner;
        private readonly Vector3 _oppositeCorner;
        private readonly string _wall;
        private readonly string _floor;
        private readonly bool _autoSubfloor;

        private readonly List<RemovedTileRecord> _removed = new();
        private readonly List<ItemRecord> _itemsRemoved = new();
        private readonly Dictionary<Vector2Int, CellState> _cellsBefore = new();
        private readonly List<IMapEditorCommand> _built = new();
        private int _wallsBuilt;
        private int _floorsBuilt;
        private int _blocked;
        private int _stuck;
        private string _blockedReason;

        public BuildRoomCommand(Vector3 corner, Vector3 oppositeCorner, string wall, string floor, bool autoSubfloor)
        {
            _corner = corner;
            _oppositeCorner = oppositeCorner;
            _wall = wall;
            _floor = floor;
            _autoSubfloor = autoSubfloor;
        }

        public bool Changed { get; private set; }

        string IToastsResult.Toast => Summary;

        /// <summary>What the last <see cref="Apply"/> did, in a line for the builder: what went up, what it replaced, what it couldn't build.</summary>
        public string Summary
        {
            get
            {
                string text = $"Room built: {_wallsBuilt} wall{(_wallsBuilt == 1 ? string.Empty : "s")}, "
                              + $"{_floorsBuilt} floor tile{(_floorsBuilt == 1 ? string.Empty : "s")}";
                int replaced = _removed.Count + _itemsRemoved.Count;
                if (replaced > 0)
                    text += $", replacing {replaced} thing{(replaced == 1 ? string.Empty : "s")}";

                if (_stuck > 0)
                    text += $". {_stuck} cell{(_stuck == 1 ? string.Empty : "s")} could not be cleared";

                if (_blocked > 0)
                {
                    text += $". {_blocked} cell{(_blocked == 1 ? string.Empty : "s")} could not be built: "
                            + (string.IsNullOrEmpty(_blockedReason) ? "something is in the way" : _blockedReason);
                }

                return text;
            }
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.BuildRoom,
                AssetName = _wall,
                SecondaryAssetName = _floor,
                PreviousPosition = _corner,
                Position = _oppositeCorner,
                AutoSubfloor = _autoSubfloor,
            };

        public void Apply(MapEditorCommandContext ctx)
        {
            Changed = false;
            _removed.Clear();
            _itemsRemoved.Clear();
            _cellsBefore.Clear();
            _built.Clear();
            _wallsBuilt = _floorsBuilt = _blocked = _stuck = 0;
            _blockedReason = null;
            if (ctx.Map == null || ctx.Construction == null
                || ctx.ResolveAsset(_wall) is not TileObjectSo wall
                || ctx.ResolveAsset(_floor) is not TileObjectSo floor)
                return;

            Vector2Int corner = CellContents.CellOf(_corner);
            Vector2Int opposite = CellContents.CellOf(_oppositeCorner);
            if (MapEditorPlacementRules.RectangleCellCount(corner, opposite) > MapEditorPlacementRules.MaxDragCells)
                return;

            List<Vector3> border = new();
            List<Vector3> interior = new();
            MapEditorPlacementRules.RoomCells(corner, opposite, border, interior);
            HashSet<Vector2Int> cells = new();
            foreach (Vector3 cell in border)
                cells.Add(CellContents.CellOf(cell));
            foreach (Vector3 cell in interior)
                cells.Add(CellContents.CellOf(cell));

            // Decals and paint need a floor under them, so they come off before it does.
            CellContents.ResetDecor(ctx, cells, _cellsBefore);
            CellContents.ClearItems(ctx, CellContents.ItemsIn(ctx, cells), _itemsRemoved);
            DisplacedTiles.Capture(ctx, _removed, () => CellContents.ClearOccupants(ctx, cells, ClearedLayers.Contains));

            foreach (Vector2Int cell in cells)
            {
                if (MapEditorPlacementRules.TurfAt(ctx.Map, CellContents.WorldOf(cell)) != null)
                    _stuck++;
            }

            _wallsBuilt = Build(ctx, wall, border);
            _floorsBuilt = Build(ctx, floor, interior);

            ctx.NotifyFloorDecalsChanged();
            Changed = _built.Count > 0 || _removed.Count > 0 || _itemsRemoved.Count > 0;
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (!Changed || ctx.Map == null || ctx.Construction == null)
                return;

            for (int index = _built.Count - 1; index >= 0; index--)
                _built[index].Revert(ctx);

            DisplacedTiles.Restore(ctx, _removed);
            foreach (ItemRecord item in _itemsRemoved)
                ctx.Construction.TryPlaceItem(item.Item, item.Position, item.Rotation, setup: item.Setup);

            foreach (KeyValuePair<Vector2Int, CellState> before in _cellsBefore)
            {
                if (!before.Value.IsEmpty)
                    CellContents.SetDecor(ctx, before.Key, before.Value);
            }

            ctx.NotifyFloorDecalsChanged();
        }

        /// <summary>
        /// Places <paramref name="part"/> on each cell as the editor would (the subfloor it needs added ahead of it), checked
        /// now against the map as the room has made it so far. A cell it still can't build is left empty.
        /// </summary>
        /// <returns>How many cells got <paramref name="part"/>.</returns>
        private int Build(MapEditorCommandContext ctx, TileObjectSo part, List<Vector3> cells)
        {
            int built = 0;
            List<IMapEditorCommand> commands = new();
            foreach (Vector3 cell in cells)
            {
                commands.Clear();
                MapEditorCommandDto dto = new()
                {
                    Kind = MapEditorCommandKind.PlaceTile,
                    AssetName = part.NameString,
                    Position = cell,
                    Direction = Direction.North,
                    ReplaceExisting = true,
                    AutoSubfloor = _autoSubfloor,
                };

                if (!MapEditorCommandFactory.TryCreatePlaceCommands(dto, ctx, commands))
                {
                    NoteBlocked(MapEditorPlacementRules.Plan(ctx.Map, part, cell, Direction.North, true, _autoSubfloor).PrimaryMessage);
                    continue;
                }

                foreach (IMapEditorCommand command in commands)
                {
                    command.Apply(ctx);
                    _built.Add(command);
                }

                // The part itself is the last of them (a subfloor it needed goes ahead of it).
                if (commands[commands.Count - 1] is PlaceTileCommand { Changed: true })
                    built++;
                else
                    NoteBlocked(null);
            }

            return built;
        }

        private void NoteBlocked(string reason)
        {
            _blocked++;
            if (string.IsNullOrEmpty(_blockedReason))
                _blockedReason = reason;
        }
    }
}
