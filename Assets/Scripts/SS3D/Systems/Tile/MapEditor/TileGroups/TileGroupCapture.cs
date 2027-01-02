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

        /// <summary>
        /// The group standing on <paramref name="cells"/>; null, with the reason, when it can't be saved. A shuttle takes what
        /// <see cref="TileGroupOutline"/> leaves of them and needs one door out: <paramref name="dock"/>, or its only one.
        /// </summary>
        public static TileGroup Capture(MapEditorCommandContext ctx, IReadOnlyCollection<Vector2Int> cells, string name, out string refusal,
            TileGroupUse use = TileGroupUse.Room, string kind = null, Vector2Int? dock = null)
        {
            TileGroupOutline outline = TileGroupOutline.Read(ctx, cells, use, out refusal);
            if (outline == null)
                return null;

            Vector2Int corner = outline.Corner;
            TileGroupDock docking = default;
            if (use == TileGroupUse.Shuttle && !TryPickDock(outline, dock, out docking, out refusal))
                return null;

            HashSet<Vector2Int> selected = new(outline.Kinds.Keys);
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
            List<SavedPlacedItemObject> items = new();
            foreach (PlacedItemObject placed in ctx.Map.PlacedItems)
            {
                if (placed == null || !selected.Contains(CellContents.CellOf(placed.transform.position)))
                    continue;

                items.Add(new SavedPlacedItemObject
                {
                    id = SavedAssetLookup.IdOf(ctx.ResolveAsset(placed.NameString)),
                    itemName = placed.NameString,
                    worldPosition = toGroup.Position(placed.transform.position),
                    rotation = placed.transform.rotation,
                    setup = ObjectSetup.Capture(placed.gameObject),
                });
            }

            RoomsOf rooms = new(use == TileGroupUse.Shuttle ? ctx.Rooms : null);
            List<TileGroupCell> saved = new();
            foreach (KeyValuePair<Vector2Int, TileGroupCellKind> cell in outline.Kinds)
            {
                ctx.Map.TryGetFloorDecalId(CellContents.WorldOf(cell.Key), out ushort decal);
                ctx.Map.TryGetFloorPaint(CellContents.WorldOf(cell.Key), out ushort paint);
                saved.Add(new TileGroupCell { cell = cell.Key - corner, kind = cell.Value, decal = decal, paint = paint, room = rooms.IndexAt(cell.Key) });
            }

            return new TileGroup
            {
                name = name,
                size = outline.Size,
                use = use,
                kind = TemplateKind.Get(use, kind).Id,
                seats = outline.Seats,
                dock = docking,
                rooms = rooms.Found.ToArray(),
                cells = saved.ToArray(),
                tiles = tiles.ToArray(),
                items = items.ToArray(),
                spawnPoints = CellMarkers.SpawnPointsIn(ctx, selected)
                    .Where(record => record.Kind is not (SpawnPointKind.PatrolBeacon or SpawnPointKind.DeliveryBeacon or SpawnPointKind.EvacDock
                        or SpawnPointKind.CargoDock))
                    .Select(record => CellMarkers.Turned(record, toGroup))
                    .ToArray(),
                gasMarkers = new SavedGasMarkerChunkPayload
                {
                    records = CellMarkers.GasMarkersIn(ctx, selected).Select(record => CellMarkers.Turned(record, toGroup)).ToArray(),
                    gasIds = GasMarkerPersistenceContributor.CurrentGasIds()?.ToArray(),
                },
            };
        }

        private static bool TryPickDock(TileGroupOutline outline, Vector2Int? wanted, out TileGroupDock dock, out string refusal)
        {
            dock = default;
            refusal = outline.Doors.Count == 0 ? "A shuttle needs a door on its hull to dock by." : "Pick the door the shuttle docks by.";
            foreach (TileGroupDock door in outline.Doors)
            {
                if (wanted == null ? outline.Doors.Count > 1 : door.cell != wanted)
                    continue;

                dock = new TileGroupDock { cell = door.cell - outline.Corner, outward = door.outward };
                refusal = null;
                return true;
            }

            return false;
        }

        /// <summary>The rooms the saved cells are in, numbered from 1 as they turn up.</summary>
        private sealed class RoomsOf
        {
            private readonly IMapEditorRooms _rooms;
            private readonly Dictionary<ushort, ushort> _numbers = new();

            public RoomsOf(IMapEditorRooms rooms) => _rooms = rooms;

            public List<TileGroupRoom> Found { get; } = new();

            public ushort IndexAt(Vector2Int cell)
            {
                ushort room = _rooms?.RoomAt(cell) ?? 0;
                if (room == 0)
                    return 0;

                if (_numbers.TryGetValue(room, out ushort number))
                    return number;

                if (!_rooms.TryDescribe(room, out TileGroupRoom described))
                    return 0;

                Found.Add(described);
                number = (ushort)Found.Count;
                _numbers[room] = number;
                return number;
            }
        }
    }
}
