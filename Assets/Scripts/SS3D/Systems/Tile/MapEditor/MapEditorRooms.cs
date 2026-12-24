using SS3D.Systems.Area;
using SS3D.Systems.Electricity;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.TileGroups;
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

        public bool TryDescribe(ushort room, out TileGroupRoom described)
        {
            described = default;
            if (!_areas.TryGetArea(new AreaId(room), out AreaRecord record))
                return false;

            described = new TileGroupRoom
            {
                name = record.DisplayName,
                department = record.ParentTag,
                ambience = record.AmbienceProfileId,
                lighting = record.LightProfileId,
                access = record.DefaultRequiredAccess.Value,
            };
            return true;
        }

        public IRoomMembershipChange Bring(IReadOnlyList<TileGroupRoom> rooms, IReadOnlyDictionary<Vector2Int, ushort> cells)
        {
            bool wasAuthored = _areas.HasAuthoredAreas;
            List<AreaRecord> made = new();
            foreach (TileGroupRoom room in rooms)
            {
                AreaRecord record = _areas.CreateAuthoredRoom(FreeName(room.name));
                if (record == null)
                    break;

                record.ParentTag = AreaDepartments.Normalize(room.department);
                record.AmbienceProfileId = room.ambience ?? string.Empty;
                record.LightProfileId = LightProfiles.Normalize(room.lighting);
                record.DefaultRequiredAccess = new AccessMask(room.access);
                UnmeteredRooms.Set(record, true);
                made.Add(record);
            }

            Dictionary<Vector2Int, ushort> assigned = new();
            foreach (KeyValuePair<Vector2Int, ushort> cell in cells)
                assigned[cell.Key] = cell.Value > 0 && cell.Value <= made.Count ? made[cell.Value - 1].Id.Value : (ushort)0;

            IRoomMembershipChange assignment = Assign(assigned);
            return made.Count == 0 && assignment == null ? null : new Brought(_areas, made, assignment, wasAuthored);
        }

        private string FreeName(string name)
        {
            string wanted = string.IsNullOrWhiteSpace(name) ? "Shuttle" : name.Trim();
            HashSet<string> taken = new(System.StringComparer.OrdinalIgnoreCase);
            foreach (AreaRecord room in _areas.GetAllAreas())
                taken.Add(room.DisplayName?.Trim() ?? string.Empty);

            string free = wanted;
            for (int number = 2; taken.Contains(free); number++)
                free = $"{wanted} {number}";
            return free;
        }

        private sealed class Brought : IRoomMembershipChange
        {
            private readonly AreaSubSystem _areas;
            private readonly List<AreaRecord> _made;
            private readonly IRoomMembershipChange _assignment;
            private readonly bool _wasAuthored;

            public Brought(AreaSubSystem areas, List<AreaRecord> made, IRoomMembershipChange assignment, bool wasAuthored)
            {
                _areas = areas;
                _made = made;
                _assignment = assignment;
                _wasAuthored = wasAuthored;
            }

            public void Undo()
            {
                _assignment?.Undo();
                for (int i = _made.Count - 1; i >= 0; i--)
                    _areas.UndoCreatedRoom(_made[i], i > 0 || _wasAuthored);
            }
        }

        private sealed class Change : IRoomMembershipChange
        {
            private readonly AreaPaintingService.AreaPaintChange _change;

            public Change(AreaPaintingService.AreaPaintChange change) => _change = change;

            public void Undo() => _change.Undo();
        }
    }
}
