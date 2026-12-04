using SS3D.Data.AssetDatabases;
using SS3D.Data.Persistence;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// Moves everything standing in a set of grid cells by one step: every tile layer, the items lying there, and the
    /// floor decals and paint. What was already in the way on the destination cells is deleted (override), and one undo
    /// puts the lot back: the movers where they stood and whatever they replaced.
    /// <para>
    /// A multi-cell object moves when any of its cells is selected, as a whole. The movers are placed without the build
    /// check: they stood together a moment ago, and the check would refuse a wall whose floor is still on its way.
    /// </para>
    /// <para>
    /// That skips the "someone is standing there" check too, so it runs first, before anything leaves the map: a wall or
    /// a door landing on a body would spawn its colliders on them and push them out into the next room. One such mover
    /// refuses the whole move (<see cref="Refusal"/>), as the single-tile move's preview does.
    /// </para>
    /// </summary>
    public sealed class MoveCellsCommand : IMapEditorCommand, IReportsChange
    {
        private readonly Vector3[] _cells;
        private readonly Vector3 _from;
        private readonly Vector3 _to;
        private readonly Vector2Int _step;

        // What the edit took off the map (the movers and what they replaced, cascades included): undo puts it back.
        private readonly List<RemovedTileRecord> _removed = new();
        // What landed on the destination, to take off again on undo.
        private readonly List<PlacedRecord> _placed = new();
        private readonly List<ItemRecord> _itemsMoved = new();
        private readonly List<ItemRecord> _itemsLanded = new();
        private readonly List<ItemRecord> _itemsReplaced = new();
        private readonly Dictionary<Vector2Int, CellState> _cellsBefore = new();

        /// <param name="cells">The cells to move (their grid centres).</param>
        /// <param name="from">One of those cells.</param>
        /// <param name="to">Where <paramref name="from"/> ends up: the move's step is <c>to - from</c>.</param>
        public MoveCellsCommand(Vector3[] cells, Vector3 from, Vector3 to)
        {
            _cells = cells ?? Array.Empty<Vector3>();
            _from = from;
            _to = to;
            _step = new Vector2Int(Mathf.RoundToInt(to.x - from.x), Mathf.RoundToInt(to.z - from.z));
        }

        public bool Changed { get; private set; }

        /// <summary>Why the last <see cref="Apply"/> moved nothing, for a toast; null when it was not refused.</summary>
        public string Refusal { get; private set; }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.MoveCells,
                Cells = _cells,
                PreviousPosition = _from,
                Position = _to,
            };

        public void Apply(MapEditorCommandContext ctx)
        {
            Changed = false;
            Refusal = null;
            _removed.Clear();
            _placed.Clear();
            _itemsMoved.Clear();
            _itemsLanded.Clear();
            _itemsReplaced.Clear();
            _cellsBefore.Clear();
            if (ctx.Map == null || ctx.Construction == null || _step == Vector2Int.zero || _cells.Length == 0)
                return;

            HashSet<Vector2Int> source = new();
            foreach (Vector3 cell in _cells)
                source.Add(CellContents.CellOf(cell));

            List<Mover> movers = CollectMovers(ctx, source);
            Vector3 shift = new(_step.x, 0f, _step.y);
            if (movers.Exists(mover => LandsOnABody(ctx, mover, shift)))
            {
                Refusal = BuildFailMessages.Format(BuildFailReason.BodyInTheWay);
                return;
            }

            List<ItemRecord> items = CellContents.ItemsIn(ctx, source);

            // The cells that get cleared: the moved selection, and under every multi-cell mover its new footprint.
            HashSet<Vector2Int> destination = new();
            foreach (Vector2Int cell in source)
                destination.Add(cell + _step);

            foreach (Mover mover in movers)
            {
                if (!mover.Tile.IsMultiTile)
                    continue;

                foreach (Vector2Int offset in mover.Tile.GetGridOffsetList(mover.Direction))
                    destination.Add(CellContents.CellOf(mover.Origin) + offset + _step);
            }

            // Decals and paint ride along; they need a floor under them, so they come off before the floor does.
            HashSet<Vector2Int> touched = new(source);
            touched.UnionWith(destination);
            CellContents.ResetDecor(ctx, touched, _cellsBefore);

            // Items: the movers off first, then whatever lay in the way.
            CellContents.ClearItems(ctx, items, _itemsMoved);
            CellContents.ClearItems(ctx, CellContents.ItemsIn(ctx, destination), _itemsReplaced);

            DisplacedTiles.Capture(ctx, _removed, () =>
            {
                // Top layer first, so a clear never cascades into something that is leaving anyway.
                movers.Sort((a, b) => b.Tile.layer.CompareTo(a.Tile.layer));
                foreach (Mover mover in movers)
                    ctx.Construction.TryClearTile(mover.Origin, mover.Tile.layer, mover.Direction);

                CellContents.ClearOccupants(ctx, destination);
            });

            // Bottom layer first: a plenum before its turf, a wall before its mounts.
            movers.Sort((a, b) => a.Tile.layer.CompareTo(b.Tile.layer));
            foreach (Mover mover in movers)
            {
                Vector3 target = mover.Origin + shift;
                if (ctx.Construction.TryPlaceTile(mover.Tile, target, mover.Direction, replaceExisting: false,
                        skipBuildCheck: true, mover.Setup, mover.Yaw).Success)
                    _placed.Add(new PlacedRecord(mover.Tile, target, mover.Direction));
            }

            foreach (ItemRecord item in _itemsMoved)
            {
                Vector3 target = item.Position + shift;
                if (ctx.Construction.TryPlaceItem(item.Item, target, item.Rotation, setup: item.Setup).Success)
                    _itemsLanded.Add(item.At(target));
            }

            foreach (Vector2Int cell in source)
            {
                if (_cellsBefore.TryGetValue(cell, out CellState state) && !state.IsEmpty)
                    CellContents.SetDecor(ctx, cell + _step, state);
            }

            ctx.NotifyFloorDecalsChanged();
            Changed = _placed.Count > 0 || _itemsLanded.Count > 0 || _removed.Count > 0;
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (!Changed || ctx.Map == null || ctx.Construction == null)
                return;

            // Decals need a floor under them, so they go while the moved floor still stands.
            CellContents.ResetDecor(ctx, _cellsBefore.Keys, _cellsBefore);

            foreach (ItemRecord item in _itemsLanded)
                ctx.Construction.TryClearItem(item.Position, item.Item);

            List<PlacedRecord> topDown = new(_placed);
            topDown.Sort((a, b) => b.Tile.layer.CompareTo(a.Tile.layer));
            foreach (PlacedRecord placed in topDown)
                ctx.Construction.TryClearTile(placed.Origin, placed.Tile.layer, placed.Direction);

            // The movers go back where they stood, and what they replaced comes back with them.
            DisplacedTiles.Restore(ctx, _removed);

            foreach (ItemRecord item in _itemsMoved)
                ctx.Construction.TryPlaceItem(item.Item, item.Position, item.Rotation, setup: item.Setup);
            foreach (ItemRecord item in _itemsReplaced)
                ctx.Construction.TryPlaceItem(item.Item, item.Position, item.Rotation, setup: item.Setup);

            foreach (KeyValuePair<Vector2Int, CellState> before in _cellsBefore)
            {
                if (!before.Value.IsEmpty)
                    CellContents.SetDecor(ctx, before.Key, before.Value);
            }

            ctx.NotifyFloorDecalsChanged();
        }

        /// <summary>Whether a wall or a door mover would land, on any cell of its footprint, on a player's body.</summary>
        private static bool LandsOnABody(MapEditorCommandContext ctx, Mover mover, Vector3 shift)
        {
            if (!TileMap.IsSolidTurf(mover.Tile))
                return false;

            foreach (Vector2Int offset in mover.Tile.GetGridOffsetList(mover.Direction))
            {
                if (ctx.Map.IsBodyInCell(mover.Origin + shift + new Vector3(offset.x, 0f, offset.y)))
                    return true;
            }

            return false;
        }

        private static List<Mover> CollectMovers(MapEditorCommandContext ctx, HashSet<Vector2Int> source)
        {
            List<Mover> movers = new();
            foreach (PlacedTileObject placed in CellContents.OccupantsOf(ctx, source))
            {
                movers.Add(new Mover(
                    placed.tileObjectSO,
                    new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y),
                    placed.Direction,
                    ObjectSetup.Capture(placed.gameObject),
                    placed.YawOffset));
            }

            return movers;
        }

        private readonly struct Mover
        {
            public Mover(TileObjectSo tile, Vector3 origin, Direction direction, SavedSetupEntry[] setup, float yaw)
            {
                Tile = tile;
                Origin = origin;
                Direction = direction;
                Setup = setup;
                Yaw = yaw;
            }

            public TileObjectSo Tile { get; }
            public Vector3 Origin { get; }
            public Direction Direction { get; }
            public SavedSetupEntry[] Setup { get; }
            public float Yaw { get; }
        }

        private readonly struct PlacedRecord
        {
            public PlacedRecord(TileObjectSo tile, Vector3 origin, Direction direction)
            {
                Tile = tile;
                Origin = origin;
                Direction = direction;
            }

            public TileObjectSo Tile { get; }
            public Vector3 Origin { get; }
            public Direction Direction { get; }
        }
    }
}
