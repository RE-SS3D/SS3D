using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.StationAi
{
    /// <summary>What one room's alarms show now.</summary>
    public readonly struct StationAiRoomReading
    {
        public StationAiRoomReading(string room, bool hasPower, IReadOnlyCollection<string> dangers)
        {
            Room = room;
            HasPower = hasPower;
            Dangers = dangers;
        }

        public string Room { get; }

        /// <summary>Without it nothing in the room reports.</summary>
        public bool HasPower { get; }

        /// <summary>"fire alarm ringing", "low pressure"; empty when all is well.</summary>
        public IReadOnlyCollection<string> Dangers { get; }
    }

    /// <summary>
    /// The air, fire and power alarms. It reports what stays changed for a few seconds, and a room that flickers only
    /// now and then, so a failing room can't fill the log.
    /// </summary>
    public sealed class StationAiAlarms : IStationSense
    {
        /// <summary>Seconds a change must last before it is news.</summary>
        public const double SettleSeconds = 3;
        /// <summary>Seconds between news of one room.</summary>
        public const double RoomSeconds = 20;
        /// <summary>Seconds at the start of a round in which alarms and power settle; what holds then is no news.</summary>
        public const double StartSeconds = 10;

        private readonly Func<IEnumerable<StationAiRoomReading>> _read;
        private readonly SortedDictionary<string, Room> _rooms = new(StringComparer.Ordinal);
        private double _started = -1;

        public StationAiAlarms(Func<IEnumerable<StationAiRoomReading>> read)
        {
            _read = read;
        }

        public IEnumerable<string> Standing
        {
            get
            {
                string alarms = string.Join("; ", _rooms.Where(room => room.Value.Told.Length > 0 && room.Value.HadPower)
                    .Select(room => $"{room.Key}: {room.Value.Told}"));
                yield return alarms.Length == 0 ? "Alarms now: none." : $"Alarms now: {alarms}.";
                string dark = string.Join(", ", _rooms.Where(room => !room.Value.HadPower).Select(room => room.Key));
                if (dark.Length > 0) yield return $"Rooms without power, which tell you nothing: {dark}.";
            }
        }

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
                    room.Told = room.Seen = dangers;
                    room.HadPower = room.HasPower = reading.HasPower;
                    continue;
                }

                if (room.Seen != dangers || room.HasPower != reading.HasPower)
                {
                    room.Seen = dangers;
                    room.HasPower = reading.HasPower;
                    room.Since = now;
                }

                if (now - room.Since < SettleSeconds || now - room.LastNews < RoomSeconds) continue;
                Tell(reading.Room, room, now, alarms, rest);
            }

            if (alarms.Count > 0) yield return new StationAiReport("ALARM. " + string.Join(" ", alarms), true);
            if (rest.Count > 0) yield return new StationAiReport(string.Join(" ", rest), false);
        }

        private static void Tell(string name, Room room, double now, List<string> alarms, List<string> rest)
        {
            if (room.HadPower != room.HasPower)
            {
                room.HadPower = room.HasPower;
                room.LastNews = now;
                if (room.HasPower) rest.Add($"{name} has power again.");
                else alarms.Add($"{name} has lost power. Nothing in it reports to you.");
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
            public bool HasPower = true;
            public bool HadPower = true;
            public double Since;
            public double LastNews = double.NegativeInfinity;
        }
    }
}
