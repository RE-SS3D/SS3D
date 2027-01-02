using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.FireSafety;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Roles;
using SS3D.Systems.Supermatter;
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
        /// <summary>How many tiles from a door someone still stands by it.</summary>
        private const float DoorReach = 2f;

        private readonly Dictionary<ushort, AreaRecord> _known = new();
        private readonly ILookup<string, AreaRecord> _named;
        private readonly HashSet<ushort> _hidden = new();
        private readonly Dictionary<string, HashSet<string>> _dangers = new();
        private readonly Dictionary<string, string[]> _air = new();
        private readonly List<DoorSpot> _spots = new();
        private readonly AreaSubSystem _areas;

        public StationAiSurvey(AreaSubSystem areas, RoleSubSystem roles, string aiName)
        {
            _areas = areas;
            foreach (AreaRecord room in areas.GetAllAreas())
            {
                if (room.AiAccess == AreaAiAccess.Hidden || string.IsNullOrWhiteSpace(room.DisplayName)) _hidden.Add(room.Id.Value);
                else _known[room.Id.Value] = room;
            }

            _named = _known.Values.ToLookup(NameOf);
            Rooms = _named.Select(room => room.Key).OrderBy(name => name, StringComparer.Ordinal).ToList();
            Core = SceneRegistry<AiCore>.All.FirstOrDefault(core => RoomOf(core.Placed) != null);
            Doors = SurveyDoors(roles, aiName);
        }

        public IReadOnlyList<string> Rooms { get; }

        public IReadOnlyList<StationAiKnownDoor> Doors { get; }

        /// <summary>The core the AI lives in; null on a map without one. Taken as the round starts.</summary>
        public AiCore Core { get; }

        /// <summary>The rooms an air alarm works the vents of.</summary>
        public IReadOnlyList<StationAiKnownAir> Air => _known.Values.GroupBy(NameOf)
            .Where(room => AirAlarmsIn(room.Key).Any())
            .Select(room => new StationAiKnownAir(room.Key, room.Any(IsOffLimits), new StationAiAirAlarm(() => AirAlarmsIn(room.Key))))
            .OrderBy(room => room.Room, StringComparer.Ordinal).ToList();

        /// <summary>The room a machine serves; null for one it doesn't know, or on a shuttle.</summary>
        public string RoomOf(PlacedTileObject placed) =>
            placed != null && placed.MapId == TileMapRegistry.StationId && _areas.TryGetAreaForDevice(placed, out AreaRecord found)
            && _known.TryGetValue(found.Id.Value, out AreaRecord room) ? NameOf(room) : null;

        /// <summary>The room something loose is in; null for one it doesn't know, for outside, or on a shuttle.</summary>
        public string RoomAt(Transform loose)
        {
            TileCoord tile = TileMaps.TileOf(loose);
            return tile.MapId == TileMapRegistry.StationId && _known.TryGetValue(RoomAt(tile.MapId, tile.Grid), out AreaRecord room) ? NameOf(room) : null;
        }

        /// <summary>The nearest door out of <paramref name="room"/> that someone at <paramref name="feet"/> stands by; null for none.</summary>
        public string DoorBy(Vector3 feet, string room)
        {
            string nearest = null;
            float best = DoorReach * DoorReach;
            foreach (DoorSpot spot in _spots)
            {
                Vector3 way = spot.Position - feet;
                float distance = (way.x * way.x) + (way.z * way.z);
                if (distance > best || (spot.Room != room && spot.Other != room)) continue;
                best = distance;
                nearest = spot.Name;
            }

            return nearest;
        }

        /// <summary>The integrity in percent of a supermatter crystal that is about to go; null while none is.</summary>
        public static float? FailingSupermatter()
        {
            float? worst = null;
            foreach (SupermatterCrystal crystal in SceneRegistry<SupermatterCrystal>.All)
                if (crystal.Status >= SupermatterStatus.Emergency && crystal.Coord.MapId == TileMapRegistry.StationId)
                    worst = Mathf.Min(worst ?? 100f, crystal.IntegrityPercent);
            return worst;
        }

        /// <summary>What the station's own grid makes and stores now; null while there is none.</summary>
        public static StationAiPowerReading? PowerSupply() =>
            SubSystems.TryGet(out ElectricitySubSystem electricity)
            && electricity.TryReadMainGrid(out float storedKwh, out float capacityKwh, out float generatedKw)
                ? new StationAiPowerReading(storedKwh, capacityKwh, generatedKw) : null;

        /// <summary>What the APC of a room shows; null when it has none. Of several rooms of one name, one in trouble counts.</summary>
        public StationAiApcReading? ReadApc(string name)
        {
            if (!SubSystems.TryGet(out ElectricitySubSystem electricity)) return null;
            StationAiApcReading? found = null;
            foreach (AreaRecord room in _named[name])
            {
                if (!_areas.TryGetAreaApc(room.Id, out IApcChannelSource source) || source is not IApcPanel apc) continue;
                if (!apc.PanelLit || !electricity.TryGetApcCircuitStats(apc, apc, out CircuitStats stats)) return default(StationAiApcReading);
                ApcControlFlags off = ApcControlFlags.None;
                foreach (ApcControlFlags channel in new[] { ApcControlFlags.Lighting, ApcControlFlags.Equipment, ApcControlFlags.Environment })
                    if (apc.SettingOf(channel) == ApcChannelSetting.Off) off |= channel;
                found = new StationAiApcReading(apc.MainBreakerOn, off, ApcControlFlags.All & ~off & ~apc.Channels, apc.StoredEnergyKwh,
                    stats.ApcBatteryCharge * 100f, stats.TotalDemandKw, stats.BatteryDraining ? stats.TotalDemandKw - stats.TotalSupplyKw : 0f);
                if (!apc.MainBreakerOn || apc.Channels != ApcControlFlags.All) return found;
            }

            return found;
        }

        /// <summary>What the alarms of every room it knows show now. Rooms of one name read as one.</summary>
        public IEnumerable<StationAiRoomReading> ReadAlarms()
        {
            _dangers.Clear();
            _air.Clear();
            foreach (AirAlarmController alarm in SceneRegistry<AirAlarmController>.All)
            {
                if (!alarm.HasArea || !alarm.HasSample || !alarm.IsReporting) continue;
                foreach (AirAlarmState state in AirWords.Keys)
                    if ((alarm.AlarmState & state) != 0) AddDanger(alarm.AreaId, AirWords[state]);
                AddAir(alarm);
            }

            foreach (FireAlarmController alarm in SceneRegistry<FireAlarmController>.All)
                if (alarm.IsRinging && alarm.ServerTryGetArea(out AreaId area)) AddDanger(area, StationAiAlarms.FireAlarm);

            foreach (IGrouping<string, AreaRecord> rooms in _known.Values.GroupBy(NameOf))
            {
                IReadOnlyCollection<string> dangers = _dangers.TryGetValue(rooms.Key, out HashSet<string> found) ? found : Array.Empty<string>();
                yield return new StationAiRoomReading(rooms.Key, rooms.Any(room => _areas.IsAreaEquipmentPowered(room.Id)), dangers,
                    _air.TryGetValue(rooms.Key, out string[] air) ? air : null);
            }
        }

        private static readonly IReadOnlyDictionary<AirAlarmState, string> AirWords = new Dictionary<AirAlarmState, string>
        {
            [AirAlarmState.LowOxygen] = "low oxygen",
            [AirAlarmState.HighCarbonDioxide] = "high carbon dioxide",
            [AirAlarmState.HighPressure] = "high pressure",
            [AirAlarmState.LowPressure] = StationAiAlarms.LostAir,
            [AirAlarmState.HighPlasma] = "plasma in the air",
            [AirAlarmState.HighTemperature] = "high temperature",
            [AirAlarmState.LowTemperature] = "low temperature",
        };

        /// <summary>
        /// Judged from what the alarm measures: one whose warning someone switched off raises none, but still shows the air.
        /// </summary>
        private void AddAir(AirAlarmController alarm)
        {
            if (!_known.TryGetValue(alarm.AreaId.Value, out AreaRecord room)) return;
            string name = NameOf(room);
            AirAlarmState wrong = AirHazard.Evaluate(new AtmosAreaSample(1, alarm.SamplePressureKpa, alarm.SampleOxygenFraction,
                alarm.SampleNitrogenFraction, alarm.SampleCarbonDioxideFraction, alarm.SamplePlasmaFraction, alarm.SampleTemperatureKelvin));
            string[] air = AirWords.Where(word => (wrong & word.Key) != 0).Select(word => word.Value).ToArray();
            // Of several alarms in one room, a bad reading counts.
            if (!_air.TryGetValue(name, out string[] known) || known.Length == 0) _air[name] = air;
        }

        /// <summary>A room's air in figures, as its air alarm shows it; null while none there shows any.</summary>
        public string MeasureAir(string room)
        {
            foreach (AirAlarmController alarm in AirAlarmsIn(room))
                if (alarm.HasSample && alarm.IsReporting)
                    return string.Format(CultureInfo.InvariantCulture, "{0:0} kPa, {1:0} °C, oxygen {2:0} %, carbon dioxide {3:0.#} %, plasma {4:0.#} %",
                        alarm.SamplePressureKpa, alarm.SampleTemperatureKelvin - 273.15f, alarm.SampleOxygenFraction * 100f,
                        alarm.SampleCarbonDioxideFraction * 100f, alarm.SamplePlasmaFraction * 100f);
            return null;
        }

        public IEnumerable<AirAlarmController> AirAlarmsIn(string room)
        {
            foreach (AirAlarmController alarm in SceneRegistry<AirAlarmController>.All)
                if (alarm.HasArea && _known.TryGetValue(alarm.AreaId.Value, out AreaRecord found) && NameOf(found) == room) yield return alarm;
        }

        /// <summary>What the machines worth knowing of in a room show; null for none.</summary>
        public string MachinesIn(string room)
        {
            foreach (SupermatterCrystal crystal in SceneRegistry<SupermatterCrystal>.All)
                if (crystal.Coord.MapId == TileMapRegistry.StationId && _known.TryGetValue(RoomAt(crystal.Coord.MapId, crystal.Coord.Grid), out AreaRecord found) && NameOf(found) == room)
                    return string.Format(CultureInfo.InvariantCulture, "The supermatter crystal: integrity {0:0} %, {1}.", crystal.IntegrityPercent,
                        crystal.Status switch
                        {
                            SupermatterStatus.Inactive => "not running",
                            SupermatterStatus.Normal => "running normally",
                            SupermatterStatus.Notify => "running hot",
                            _ => "taking damage",
                        });
            return null;
        }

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
                found.Add((door, IsOffLimits(room) || (other != null && IsOffLimits(other))));
            }

            string[] names = StationAiDoorNames.For(places);
            for (int i = 0; i < names.Length; i++)
                _spots.Add(new DoorSpot(names[i], places[i].Room, places[i].Other, found[i].Door.transform.position));
            return found.Select((door, i) => new StationAiKnownDoor(names[i], OpenedBy(door.Door, roles), door.IsOffLimits, new StationAiAirlock(door.Door, aiName), places[i].Room, places[i].Other))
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

        /// <summary>Marked so on the map, or the room of its own core: it can't lock its caretakers out (ai-cyborgs.md §2).</summary>
        private bool IsOffLimits(AreaRecord room) => room.AiAccess == AreaAiAccess.OffLimits || (Core != null && NameOf(room) == RoomOf(Core.Placed));

        private static string NameOf(AreaRecord room) => StationAiText.OneLine(room.DisplayName, 60);

        /// <summary>Where a known door stands, and the rooms it joins.</summary>
        private readonly struct DoorSpot
        {
            public DoorSpot(string name, string room, string other, Vector3 position)
            {
                Name = name;
                Room = room;
                Other = other;
                Position = position;
            }

            public string Name { get; }
            public string Room { get; }
            public string Other { get; }
            public Vector3 Position { get; }
        }
    }
}
