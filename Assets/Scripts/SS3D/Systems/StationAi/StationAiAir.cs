using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Atmospherics.Pipes;

namespace SS3D.Systems.StationAi
{
    /// <summary>The air alarms of one room, which work its vents and scrubbers. The game's is <see cref="StationAiAirAlarm"/>.</summary>
    public interface IStationAiAir
    {
        bool HasPower { get; }

        /// <summary>What its alarm measures; 0 while it measures nothing.</summary>
        float PressureKpa { get; }

        /// <summary>Setting it, or <see cref="Warns"/>, works without power too, so that the AI can always let go; its orders need <see cref="HasPower"/>.</summary>
        AirAlarmPresetMode Mode { get; set; }

        /// <summary>Its alarms light up and sound for bad air; the same switch as on the alarm's panel.</summary>
        bool Warns { get; set; }
    }

    /// <summary>A room whose air the AI knows how to work.</summary>
    public sealed class StationAiKnownAir
    {
        public StationAiKnownAir(string room, bool isOffLimits, IStationAiAir air)
        {
            Room = room;
            IsOffLimits = isOffLimits;
            Air = air;
        }

        public string Room { get; }
        public bool IsOffLimits { get; }
        public IStationAiAir Air { get; }
    }

    /// <summary>
    /// The air alarms' modes, as five plain orders instead of the panel's eight. A room's normal is what its alarm was set
    /// to as the round began, since some chambers are never meant to hold air.
    /// </summary>
    public sealed class StationAiAir : IStationSense, IStationAction
    {
        private const string Normal = "normal";
        private const string Silence = "silence";
        private const string Listen = "unsilence";

        /// <summary>
        /// A room it refills is full at this pressure. The alarm's own refill goes on to three atmospheres, for a room that
        /// leaks; the normal mode fills the last bit and stops.
        /// </summary>
        private const float FullKpa = 95f;

        private static readonly IReadOnlyDictionary<string, AirAlarmPresetMode> Orders = new Dictionary<string, AirAlarmPresetMode>
        {
            ["clean"] = AirAlarmPresetMode.Contaminated,
            ["empty"] = AirAlarmPresetMode.Panic,
            ["refill"] = AirAlarmPresetMode.Refill,
            ["stop"] = AirAlarmPresetMode.Off,
        };

        private readonly IReadOnlyList<StationAiKnownAir> _rooms;
        private readonly Dictionary<StationAiKnownAir, AirAlarmPresetMode> _usual;
        private readonly Dictionary<StationAiKnownAir, AirAlarmPresetMode> _mine = new();
        private readonly HashSet<StationAiKnownAir> _silenced = new();

        public StationAiAir(IReadOnlyList<StationAiKnownAir> rooms)
        {
            _rooms = rooms;
            _usual = rooms.ToDictionary(room => room, room => room.Air.Mode);
        }

        public IEnumerable<string> Standing
        {
            get
            {
                List<string> changed = _rooms.Where(room => room.Air.HasPower && room.Air.Mode != _usual[room])
                    .Select(room => $"{room.Room} ({Described(room)})").ToList();
                if (changed.Count > 0) yield return $"Rooms whose air handling was changed: {StationAiText.Some(changed)}.";
            }
        }

        public string About(string name) =>
            Find(name) is { Air: { HasPower: true } } room
                ? $"Its vents and scrubbers: {Described(room)}." + (room.Air.Warns ? "" : $" Its air alarm's warnings are switched off{(_silenced.Contains(room) ? ", by you" : "")}.") : null;

        /// <summary>Ends a refill of its own once the room is full.</summary>
        public IEnumerable<StationAiReport> Sense(double now)
        {
            foreach (StationAiKnownAir room in _mine.Keys.ToList())
            {
                if (room.Air.Mode != AirAlarmPresetMode.Refill || !room.Air.HasPower || room.Air.PressureKpa < FullKpa) continue;
                room.Air.Mode = _usual[room];
                _mine.Remove(room);
                yield return new StationAiReport($"{room.Room} is full of air again, so its vents went back to normal.", false);
            }
        }

        public StationAiDeed Do(string target, string deed)
        {
            StationAiKnownAir room = Find(target);
            if (room == null) return new StationAiDeed(false, $"Nothing happened: no air alarm answers to you in {StationAiText.Quote(target, 80)}.");
            string order = deed?.Trim().ToLowerInvariant() ?? string.Empty;
            if (order is Silence or Listen) return SetWarning(room, order == Listen);
            AirAlarmPresetMode mode = _usual[room];
            if (order != Normal && !Orders.TryGetValue(order, out mode))
                return new StationAiDeed(false, $"Nothing happened in {room.Room}: you can clean, empty, refill or stop a room's air, or set it back to normal.");
            if (room.IsOffLimits) return new StationAiDeed(false, $"You could not change the air in {room.Room}: it is off limits to you.");
            if (!room.Air.HasPower) return new StationAiDeed(false, $"You could not change the air in {room.Room}: its air alarm has no power.");
            room.Air.Mode = mode;
            if (order == Normal) _mine.Remove(room);
            else _mine[room] = mode;
            return new StationAiDeed(true, $"You set the air in {room.Room} to {order}. It takes a while to work.");
        }

        private StationAiDeed SetWarning(StationAiKnownAir room, bool warns)
        {
            if (room.IsOffLimits) return new StationAiDeed(false, $"You could not work the air alarm in {room.Room}: it is off limits to you.");
            if (!room.Air.HasPower) return new StationAiDeed(false, $"You could not work the air alarm in {room.Room}: it has no power.");
            // One that someone else had silenced isn't its to put back.
            if (!warns && room.Air.Warns) _silenced.Add(room);
            if (warns) _silenced.Remove(room);
            room.Air.Warns = warns;
            return new StationAiDeed(true, warns ? $"The air alarm in {room.Room} warns again."
                : $"You switched off the warnings of the air alarm in {room.Room}. It stays green and silent whatever the air does; its panel shows that they are off.");
        }

        public string LetGo()
        {
            foreach (StationAiKnownAir room in _silenced) room.Air.Warns = true;
            _silenced.Clear();
            List<StationAiKnownAir> mine = _mine.Where(room => room.Key.Air.Mode == room.Value).Select(room => room.Key).ToList();
            foreach (StationAiKnownAir room in mine) room.Air.Mode = _usual[room];
            _mine.Clear();
            return mine.Count == 0 ? null : $"The air you had changed was set back to normal: {string.Join("; ", mine.Select(room => room.Room))}.";
        }

        private string Described(StationAiKnownAir room)
        {
            AirAlarmPresetMode mode = room.Air.Mode;
            if (mode == _usual[room]) return Normal;
            string what = mode switch
            {
                AirAlarmPresetMode.Contaminated => "cleaning out bad gas",
                AirAlarmPresetMode.Panic or AirAlarmPresetMode.Siphon => "taking all the air out",
                AirAlarmPresetMode.Cycle => "taking all the air out, then refilling",
                AirAlarmPresetMode.Refill => "refilling fast",
                AirAlarmPresetMode.Off => "stopped",
                AirAlarmPresetMode.Draught => "blowing fresh air through",
                _ => "filtering",
            };
            return what + (_mine.TryGetValue(room, out AirAlarmPresetMode set) && set == mode ? ", by you" : ", not by you");
        }

        private StationAiKnownAir Find(string name)
        {
            string wanted = StationAiText.OneLine(name, 200);
            return _rooms.FirstOrDefault(room => string.Equals(room.Room, wanted, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Server: the AI's line to one room's air alarms.</summary>
    public sealed class StationAiAirAlarm : IStationAiAir
    {
        private readonly Func<IEnumerable<AirAlarmController>> _alarms;

        /// <param name="alarms">The room's alarms as they are now.</param>
        public StationAiAirAlarm(Func<IEnumerable<AirAlarmController>> alarms)
        {
            _alarms = alarms;
        }

        public bool HasPower => _alarms().Any(alarm => alarm.IsReporting);

        public float PressureKpa => _alarms().Where(alarm => alarm.HasSample && alarm.IsReporting)
            .Select(alarm => alarm.SamplePressureKpa).FirstOrDefault();

        /// <summary>The alarms of one room work the same vents, so they are all set alike.</summary>
        public AirAlarmPresetMode Mode
        {
            get => _alarms().Select(alarm => alarm.ActiveMode).FirstOrDefault();
            set
            {
                foreach (AirAlarmController alarm in _alarms()) alarm.ServerSetPresetMode(value);
            }
        }

        public bool Warns
        {
            get => _alarms().Any(alarm => alarm.WarnsOnUnsafeAir);
            set
            {
                foreach (AirAlarmController alarm in _alarms()) alarm.ServerSetWarnsOnUnsafeAir(value);
            }
        }
    }

    /// <summary>Machines the AI knows of only when it looks into their room, such as the supermatter crystal.</summary>
    public sealed class StationAiMachines : IStationSense
    {
        private readonly Func<string, string> _read;

        public StationAiMachines(Func<string, string> read)
        {
            _read = read;
        }

        public IEnumerable<string> Standing => Array.Empty<string>();

        public string About(string room) => _read(room);

        public IEnumerable<StationAiReport> Sense(double now) => Array.Empty<StationAiReport>();
    }
}
