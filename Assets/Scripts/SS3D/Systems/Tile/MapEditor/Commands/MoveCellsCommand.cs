using SS3D.Systems.Tile.MapEditor.TileGroups;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// Moves everything standing in a set of grid cells by one step, and may turn it by quarter turns: every tile layer,
    /// the items lying there, the floor decals and paint, the spawn points and gas markers, and (on a map with authored
    /// rooms) which room each cell belongs to. What was already in the way on the destination cells is deleted, except
    /// that a wall landing on a wall joins it (<see cref="CellLanding"/>), and one undo puts the lot back: the movers where
    /// they stood and whatever they replaced.
    /// <para>
    /// A multi-cell object moves when any of its cells is selected, as a whole. A wall or a door that would land on a
    /// player's body refuses the whole move (<see cref="Refusal"/>), as the single-tile move's preview does.
    /// </para>
    /// </summary>
    public sealed class MoveCellsCommand : IMapEditorCommand, IReportsChange, IMayBeRefused, IToastsResult
    {
        private readonly Vector3[] _cells;
        private readonly Vector3 _from;
        private readonly Vector3 _to;
        private readonly GridTurn _turn;
        private readonly bool _keepUnderEmpty;
        private readonly CellLanding _landing = new();
        private IRoomMembershipChange _rooms;

        /// <param name="cells">The cells to move (their grid centres).</param>
        /// <param name="from">One of those cells.</param>
        /// <param name="to">Where <paramref name="from"/> ends up.</param>
        /// <param name="quarterTurns">Clockwise quarter turns the cells make around it.</param>
        /// <param name="keepUnderEmpty">Whether cells with nothing on them leave their destination as it is, rather than clear it.</param>
        public MoveCellsCommand(Vector3[] cells, Vector3 from, Vector3 to, int quarterTurns = 0, bool keepUnderEmpty = false)
        {
            _cells = cells ?? Array.Empty<Vector3>();
            _from = from;
            _to = to;
            _turn = new GridTurn(CellContents.CellOf(from), CellContents.CellOf(to), quarterTurns);
            _keepUnderEmpty = keepUnderEmpty;
        }

        public bool Changed { get; private set; }

        /// <summary>
        /// Whether spawn points go with the cells. Off for a sandbox builder, who may neither place nor clear one
        /// (<see cref="MapEditorSandboxRules"/>): the spawn points stay where they are, and none is replaced.
        /// </summary>
        public bool MovesSpawnPoints { get; set; } = true;

        /// <summary>Why the last <see cref="Apply"/> moved nothing, for a toast; null when it was not refused.</summary>
        public string Refusal { get; private set; }

        string IToastsResult.Toast => Refusal;

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.MoveCells,
                Cells = _cells,
                PreviousPosition = _from,
                Position = _to,
                Direction = GridTurn.DirectionOf(_turn.Quarters),
                KeepUnderEmpty = _keepUnderEmpty,
            };

        public void Apply(MapEditorCommandContext ctx)
        {
            Changed = false;
            Refusal = null;
            _rooms = null;
            if (ctx.Map == null || ctx.Construction == null || _turn.IsIdentity || _cells.Length == 0)
                return;

            LandingPlan plan = new() { Turn = _turn, TouchesSpawnPoints = MovesSpawnPoints };
            foreach (Vector3 cell in _cells)
                plan.Source.Add(CellContents.CellOf(cell));

            if (_keepUnderEmpty)
                DropEmptyCells(ctx, plan.Source);

            foreach (PlacedTileObject placed in CellContents.OccupantsOf(ctx, plan.Source))
                plan.Movers.Add(LandingTile.Of(placed));

            if (CellLanding.BodyInTheWay(ctx, plan))
            {
                Refusal = BuildFailMessages.Format(BuildFailReason.BodyInTheWay);
                return;
            }

            // Which room each moving cell belongs to, read before anything moves.
            Dictionary<Vector2Int, ushort> roomsMoving = ctx.Rooms is { IsAuthored: true } ? new() : null;
            foreach (Vector2Int cell in plan.Source)
            {
                plan.Destination.Add(_turn.Cell(cell));
                if (roomsMoving != null)
                    roomsMoving[cell] = ctx.Rooms.RoomAt(cell);
            }

            _landing.Run(ctx, plan);

            // The rooms last, once the floors stand where they are going: a room left with no floor is retired.
            if (roomsMoving != null)
            {
                Dictionary<Vector2Int, ushort> membership = new();
                foreach (Vector2Int cell in plan.Source)
                    membership[cell] = 0;

                foreach (KeyValuePair<Vector2Int, ushort> moving in roomsMoving)
                    membership[_turn.Cell(moving.Key)] = moving.Value;

                _rooms = ctx.Rooms.Assign(membership);
            }

            _landing.Notify(ctx);
            Changed = _landing.Changed || _rooms != null;
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (!Changed || ctx.Map == null || ctx.Construction == null)
                return;

            _landing.Revert(ctx);
            _rooms?.Undo();
            _rooms = null;
            _landing.Notify(ctx);
        }

        private static void DropEmptyCells(MapEditorCommandContext ctx, HashSet<Vector2Int> cells)
        {
            HashSet<Vector2Int> withItems = new();
            foreach (ItemRecord item in CellContents.ItemsIn(ctx, cells))
                withItems.Add(CellContents.CellOf(item.Position));

            cells.RemoveWhere(cell => !withItems.Contains(cell) && TileGroup.KindAt(ctx.Map, cell) == TileGroupCellKind.Empty);
        }
    }
}
