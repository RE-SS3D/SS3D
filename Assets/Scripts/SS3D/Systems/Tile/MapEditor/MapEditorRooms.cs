using SS3D.Systems.Area;
using SS3D.Systems.Tile.MapEditor.Commands;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>The area system as the editor's range commands see it (<see cref="IMapEditorRooms"/>).</summary>
    internal sealed class MapEditorRooms : IMapEditorRooms
    {
        private readonly AreaSubSystem _areas;
        private readonly TileMap _map;

        public MapEditorRooms(AreaSubSystem areas, TileMap map)
        {
            _areas = areas;
            _map = map;
        }

        public bool IsAuthored => _areas.HasAuthoredAreas;

        public ushort RoomAt(Vector2Int cell) =>
            _map.TryGetAreaId(new TileCoord(_map.MapId, cell), out ushort room) ? room : (ushort)0;

        public IRoomMembershipChange Assign(IReadOnlyDictionary<Vector2Int, ushort> rooms) =>
            _areas.TryAssignRooms(rooms, out AreaPaintingService.AreaPaintChange change) ? new Change(change) : null;

        private sealed class Change : IRoomMembershipChange
        {
            private readonly AreaPaintingService.AreaPaintChange _change;

            public Change(AreaPaintingService.AreaPaintChange change) => _change = change;

            public void Undo() => _change.Undo();
        }
    }
}
