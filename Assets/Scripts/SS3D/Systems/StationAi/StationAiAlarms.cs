using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.StationAi
{
    /// <summary>What one room's alarms show now.</summary>
    public readonly struct StationAiRoomReading
    {
        public StationAiRoomReading(string room, bool hasPower, IReadOnlyCollection<string> dangers, IReadOnlyCollection<string> air)
        {
            Air = air;
            Room = room;
            HasPower = hasPower;
            Dangers = dangers;
        }

        public string Room { get; }

        /// <summary>Without it nothing in the room reports.</summary>
        public bool HasPower { get; }

        /// <summary>"fire alarm ringing", "low pressure"; empty when all is well.</summary>
        public IReadOnlyCollection<string> Dangers { get; }

        /// <summary>What is wrong with the air, whether or not an alarm warns of it; empty for normal air, null when nothing there measures it.</summary>
        public IReadOnlyCollection<string> Air { get; }
    }

    /// <summary>
    /// The air, fire and power alarms. A fire alarm is news the moment it rings. The rest is news once it stays changed
    /// for a few seconds, and a room that flickers only now and then, so a failing room can't fill the log.
    /// </summary>
    public sealed class StationAiAlarms : IStationSense
    {
        /// <summary>What a ringing fire alarm reads as. It latches until someone resets it, so there is nothing to wait out.</summary>
        public const string FireAlarm = "fire alarm ringing";
        public const string LostAir = "low pressure";
        /// <summary>Seconds a change must last before it is news.</summary>
        public const double SettleSeconds = 3;
        /// <summary>Seconds between news of one room.</summary>
        public const double RoomSeconds = 20;
        /// <summary>Seconds at the start of a round in which alarms and power settle; what holds then is no news.</summary>
        public const double StartSeconds = 10;

        private readonly Func<IEnumerable<StationAiRoomReading>> _read;
        private readonly Func<string, string> _measure;
        private readonly Func<string, string> _fault;
        private readonly SortedDictionary<string, Room> _rooms = new(StringComparer.Ordinal);
        private double _started = -1;

        /// <param name="measure">A room's air in figures, as its air alarm shows it; null for none.</param>
        /// <param name="fault">Why a dark room is dark, as its APC shows it; null for unknown.</param>
        public StationAiAlarms(Func<IEnumerable<StationAiRoomReading>> read, Func<string, string> measure = null, Func<string, string> fault = null)
        {
            _fault = fault;
            _measure = measure;
            _read = read;
        }

        /// <summary>Rooms that burn or lose their air, but for those that did as the round began: some are kept without air.</summary>
        public List<string> Struck => _rooms.Where(room => room.Value.HadPower && (Has(room.Value, FireAlarm) || Has(room.Value, LostAir)))
            .Select(room => room.Key).ToList();

        public IEnumerable<string> Standing
        {
            get
            {
                List<(string Name, string Trouble)> known = new();
                List<string> dark = new();
                List<string> unmeasured = new();
                foreach (StationAiRoomReading room in _read())
                {
                    if (!room.HasPower)
                    {
                        string fault = _fault?.Invoke(room.Room);
                        dark.Add(fault == null ? room.Room : $"{room.Room} ({fault})");
                        continue;
                    }

                    if (room.Air == null) unmeasured.Add(room.Room);
                    string trouble = TroubleIn(room);
                    if (trouble.Length > 0) known.Add((room.Room, $"{room.Room} ({trouble})"));
                }

                // The worst first, as a long list is cut short.
                List<string> rooms = known.OrderByDescending(room => room.Trouble.Contains(FireAlarm)).ThenByDescending(room => room.Trouble.Contains(LostAir))
                    .ThenBy(room => room.Name, StringComparer.Ordinal).Select(room => room.Trouble).ToList();
                // As with the doors: whatever isn't named here is taken to be normal.
                yield return rooms.Count > 0 ? $"Rooms in trouble now: {StationAiText.Some(rooms)}."
                    : dark.Count + unmeasured.Count > 0 ? "Rooms in trouble now: none that you know of." : "Rooms in trouble now: none.";
                if (dark.Count > 0) yield return $"Rooms without power, so nothing there reports: {StationAiText.Some(dark)}.";
                if (unmeasured.Count > 0) yield return $"Rooms where nothing measures the air: {StationAiText.Some(unmeasured)}.";
            }
        }

        public string About(string name)
        {
            foreach (StationAiRoomReading room in _read())
            {
                if (room.Room != name) continue;
                if (!room.HasPower) return "It has no power, so its alarms report nothing.";
                string trouble = TroubleIn(room);
                string figures = _measure?.Invoke(name);
                return (trouble.Length > 0 ? $"Trouble: {trouble}." : room.Air == null ? "No alarm rings." : "No alarm rings and the air is normal.")
                    + (figures == null ? " Nothing there measures the air." : $" The air: {figures}.");
            }

            return null;
        }

        private static string TroubleIn(StationAiRoomReading room) =>
            string.Join(", ", room.Dangers.Concat(room.Air ?? Array.Empty<string>()).Distinct().OrderBy(danger => danger, StringComparer.Ordinal));

        public IEnumerable<StationAiReport> Sense(double now)
        {
            if (_started < 0) _started = now;
            bool isStarting = now - _started < StartSeconds;
            List<string> alarms = new();
            List<string> rest = new();
            foreach (StationAiRoomReading reading in _read())
            {
                string dangers = string.Join(", ", reading.Dangers.OrderBy(danger => danger, StringComparer.Ordinal));
                if (!_rooms.TryGetValue(reading.Room, out Room room)) _rooms[reading.Room] = room = new Room();
                if (isStarting)
                {
                    room.AtStart = room.Told = room.Seen = dangers;
                    room.HadPower = room.HasPower = reading.HasPower;
                    continue;
                }

                if (room.Seen != dangers || room.HasPower != reading.HasPower)
                {
                    room.Seen = dangers;
                    room.HasPower = reading.HasPower;
                    room.Since = now;
                }

                bool isFire = reading.HasPower && reading.Dangers.Contains(FireAlarm) && !room.Told.Contains(FireAlarm)
                    && now - room.LastFire >= RoomSeconds;
                if (isFire) room.LastFire = now;
                else if (now - room.Since < SettleSeconds || now - room.LastNews < RoomSeconds) continue;
                Tell(reading.Room, room, now, alarms, rest);
            }

            if (alarms.Count > 0) yield return new StationAiReport("ALARM. " + string.Join(" ", alarms), true);
            if (rest.Count > 0) yield return new StationAiReport(string.Join(" ", rest), false);
        }

        private static bool Has(Room room, string danger) => room.Told.Contains(danger) && !room.AtStart.Contains(danger);

        private void Tell(string name, Room room, double now, List<string> alarms, List<string> rest)
        {
            if (room.HadPower != room.HasPower)
            {
                room.HadPower = room.HasPower;
                room.LastNews = now;
                if (room.HasPower) rest.Add($"{name} has power again.");
                else alarms.Add($"{name} has lost power{(_fault?.Invoke(name) is { } fault ? ": " + fault : string.Empty)}. Nothing in it reports to you.");
            }

            // A dark room's alarms haven't cleared; they have gone quiet.
            if (!room.HasPower || room.Told == room.Seen) return;
            bool isWorse = room.Seen.Split(", ").Except(room.Told.Split(", ")).Any(danger => danger.Length > 0);
            room.Told = room.Seen;
            room.LastNews = now;
            if (room.Seen.Length == 0) rest.Add($"Alarms in {name} have cleared.");
            else if (isWorse) alarms.Add($"{name}: {room.Seen}.");
            else rest.Add($"{name} now has only: {room.Seen}.");
        }

        private sealed class Room
        {
            public string Seen = string.Empty;
            public string Told = string.Empty;
            public string AtStart = string.Empty;
            public bool HasPower = true;
            public bool HadPower = true;
            public double Since;
            public double LastNews = double.NegativeInfinity;
            public double LastFire = double.NegativeInfinity;
        }
    }
}
