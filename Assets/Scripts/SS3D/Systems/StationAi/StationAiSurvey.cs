using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.FireSafety;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Roles;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Server: reads the station the map holds into words, once, as the round starts: its rooms, its doors by the rooms
    /// they join and who opens them. Rooms marked hidden (<see cref="AreaAiAccess"/>) are left out with everything in
    /// them, so nothing later can name one.
    /// </summary>
    public sealed class StationAiSurvey
    {
        private readonly Dictionary<ushort, AreaRecord> _known = new();
        private readonly HashSet<ushort> _hidden = new();
        private readonly Dictionary<string, HashSet<string>> _dangers = new();
        private readonly AreaSubSystem _areas;

        public StationAiSurvey(AreaSubSystem areas, RoleSubSystem roles, string aiName)
        {
            _areas = areas;
            foreach (AreaRecord room in areas.GetAllAreas())
            {
                if (room.AiAccess == AreaAiAccess.Hidden || string.IsNullOrWhiteSpace(room.DisplayName)) _hidden.Add(room.Id.Value);
                else _known[room.Id.Value] = room;
            }

            Rooms = _known.Values.Select(NameOf).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToList();
            Doors = SurveyDoors(roles, aiName);
        }

        public IReadOnlyList<string> Rooms { get; }

        public IReadOnlyList<StationAiKnownDoor> Doors { get; }

        /// <summary>What the alarms of every room it knows show now. Rooms of one name read as one.</summary>
        public IEnumerable<StationAiRoomReading> ReadAlarms()
        {
            _dangers.Clear();
            foreach (AirAlarmController alarm in SceneRegistry<AirAlarmController>.All)
            {
                if (!alarm.HasArea || !alarm.HasSample || !alarm.IsReporting) continue;
                foreach (AirAlarmState state in AirWords.Keys)
                    if ((alarm.AlarmState & state) != 0) AddDanger(alarm.AreaId, AirWords[state]);
            }

            foreach (FireAlarmController alarm in SceneRegistry<FireAlarmController>.All)
                if (alarm.IsRinging && alarm.ServerTryGetArea(out AreaId area)) AddDanger(area, "fire alarm ringing");

            foreach (IGrouping<string, AreaRecord> rooms in _known.Values.GroupBy(NameOf))
            {
                IReadOnlyCollection<string> dangers = _dangers.TryGetValue(rooms.Key, out HashSet<string> found) ? found : Array.Empty<string>();
                yield return new StationAiRoomReading(rooms.Key, rooms.Any(room => _areas.IsAreaEquipmentPowered(room.Id)), dangers);
            }
        }

        private static readonly IReadOnlyDictionary<AirAlarmState, string> AirWords = new Dictionary<AirAlarmState, string>
        {
            [AirAlarmState.LowOxygen] = "low oxygen",
            [AirAlarmState.HighCarbonDioxide] = "high carbon dioxide",
            [AirAlarmState.HighPressure] = "high pressure",
            [AirAlarmState.LowPressure] = "low pressure",
            [AirAlarmState.HighPlasma] = "plasma in the air",
            [AirAlarmState.HighTemperature] = "high temperature",
            [AirAlarmState.LowTemperature] = "low temperature",
        };

        private void AddDanger(AreaId area, string danger)
        {
            if (!_known.TryGetValue(area.Value, out AreaRecord room)) return;
            string name = NameOf(room);
            if (!_dangers.TryGetValue(name, out HashSet<string> found)) _dangers[name] = found = new HashSet<string>();
            found.Add(danger);
        }

        private List<StationAiKnownDoor> SurveyDoors(RoleSubSystem roles, string aiName)
        {
            List<(AirLockOpener Door, bool IsOffLimits)> found = new();
            List<StationAiDoorPlace> places = new();
            foreach (AirLockOpener door in SceneRegistry<AirLockOpener>.All)
            {
                if (!door.TryGetComponent(out PlacedTileObject placed) || placed.MapId != TileMapRegistry.StationId) continue;
                (ushort one, ushort two) = SidesOf(placed);
                // A door takes the stricter mark of its two rooms: one side hidden hides it.
                if (_hidden.Contains(one) || _hidden.Contains(two)) continue;
                _known.TryGetValue(one, out AreaRecord room);
                _known.TryGetValue(two, out AreaRecord other);
                if (room == null) (room, other) = (other, null);
                if (room == null) continue;
                Vector2Int cell = placed.WorldOrigin;
                places.Add(new StationAiDoorPlace(NameOf(room), other == null ? null : NameOf(other), cell.x, cell.y));
                found.Add((door, room.AiAccess == AreaAiAccess.OffLimits || other?.AiAccess == AreaAiAccess.OffLimits));
            }

            string[] names = StationAiDoorNames.For(places);
            return found.Select((door, i) => new StationAiKnownDoor(names[i], OpenedBy(door.Door, roles), door.IsOffLimits, new StationAiAirlock(door.Door, aiName)))
                .OrderBy(door => door.Name, StringComparer.Ordinal).ToList();
        }

        /// <summary>The rooms before and behind a door, 0 for none.</summary>
        private static (ushort, ushort) SidesOf(PlacedTileObject placed)
        {
            List<Vector2Int> cells = TileFootprint.WorldCells(placed);
            // A door faces the way people pass through it.
            Vector2Int through = placed.Direction is Direction.East or Direction.West ? Vector2Int.right : Vector2Int.up;
            ushort ahead = 0, behind = 0, own = 0;
            foreach (Vector2Int cell in cells)
            {
                if (own == 0) own = RoomAt(placed.MapId, cell);
                if (ahead == 0 && !cells.Contains(cell + through)) ahead = RoomAt(placed.MapId, cell + through);
                if (behind == 0 && !cells.Contains(cell - through)) behind = RoomAt(placed.MapId, cell - through);
            }

            // The tile the door stands on counts for a side that has no room, unless it is the room across.
            if (ahead == 0 && own != behind) ahead = own;
            else if (behind == 0 && own != ahead) behind = own;
            return (ahead, behind);
        }

        private static ushort RoomAt(int mapId, Vector2Int cell) =>
            TileMaps.MapWithId(mapId).TryGetAreaId(new TileCoord(mapId, cell), out ushort room) ? room : (ushort)0;

        private static string OpenedBy(AirLockOpener door, RoleSubSystem roles)
        {
            if (!door.TryGetComponent(out AirLockAccessGate gate)) return "everyone";
            List<string> jobs = roles.Jobs.Select(job => job.Name).ToList();
            List<string> opening = jobs.Where(job => gate.Allows(roles.StartingAccessOf(job))).ToList();
            return opening.Count == jobs.Count ? "everyone" : opening.Count == 0 ? "nobody's job" : string.Join(", ", opening);
        }

        private static string NameOf(AreaRecord room) => StationAiText.OneLine(room.DisplayName, 60);
    }
}
