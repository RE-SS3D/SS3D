using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SS3D.Systems.Electricity;

namespace SS3D.Systems.StationAi
{
    /// <summary>What a room's APC shows now.</summary>
    public readonly struct StationAiApcReading
    {
        /// <param name="off">Channels somebody switched off.</param>
        /// <param name="shed">Channels the APC itself cut, as its cell is low.</param>
        /// <param name="shortKw">What the grid gives too little, so that the cell drains; 0 while the grid covers the room.</param>
        public StationAiApcReading(bool isMainOn, ApcControlFlags off, ApcControlFlags shed, float cellKwh, float cellPercent, float loadKw, float shortKw)
        {
            IsAnswering = true;
            IsMainOn = isMainOn;
            Off = off;
            Shed = shed;
            CellKwh = cellKwh;
            CellPercent = cellPercent;
            LoadKw = loadKw;
            ShortKw = shortKw;
        }

        /// <summary>False for the default: a dead APC, which can't say what ails it.</summary>
        public bool IsAnswering { get; }

        public bool IsMainOn { get; }

        public ApcControlFlags Off { get; }

        public ApcControlFlags Shed { get; }

        public float CellKwh { get; }

        public float CellPercent { get; }

        public float LoadKw { get; }

        public float ShortKw { get; }
    }

    /// <summary>
    /// The rooms' APCs. "Now" names the rooms that live on their cell, and <see cref="StationAiAlarms"/> says with each dark
    /// room what its APC shows; the rest waits for a look. The AI reads an APC and can't switch it (ai-cyborgs.md §3).
    /// </summary>
    public sealed class StationAiApcs : IStationSense
    {
        private static readonly (ApcControlFlags Channel, string Name)[] Channels =
        {
            (ApcControlFlags.Equipment, "equipment"), (ApcControlFlags.Lighting, "lights"), (ApcControlFlags.Environment, "air"),
        };

        private readonly IReadOnlyList<string> _rooms;
        private readonly Func<string, StationAiApcReading?> _read;

        /// <param name="read">Null for a room without an APC.</param>
        public StationAiApcs(IReadOnlyList<string> rooms, Func<string, StationAiApcReading?> read)
        {
            _rooms = rooms;
            _read = read;
        }

        public IEnumerable<string> Standing
        {
            get
            {
                List<(string Room, StationAiApcReading Apc)> draining = new();
                foreach (string room in _rooms)
                    if (_read(room) is { IsAnswering: true, IsMainOn: true, ShortKw: > 0f } apc) draining.Add((room, apc));
                if (draining.Count == 0) yield break;
                // Those that go dark first lead, as a long list is cut short.
                yield return "Rooms that run on the cell in their APC, because the grid gives them too little: "
                    + StationAiText.Some(draining.OrderBy(room => room.Apc.CellKwh / room.Apc.ShortKw).Select(room => $"{room.Room} ({Cell(room.Apc)})").ToList()) + ".";
            }
        }

        /// <summary>No news of its own: a room that goes dark is the alarms', a grid that fails <see cref="StationAiPower"/>'s.</summary>
        public IEnumerable<StationAiReport> Sense(double now) => Array.Empty<StationAiReport>();

        /// <summary>Why a room is dark, as far as its APC shows; null when the APC shows nothing wrong.</summary>
        public string Fault(string room)
        {
            if (_read(room) is not { } apc) return null;
            if (!apc.IsAnswering) return "its APC doesn't answer";
            if (!apc.IsMainOn) return "the main breaker on its APC is off";
            if ((apc.Off & ApcControlFlags.Equipment) != 0) return "the equipment breaker on its APC is off";
            return (apc.Shed & ApcControlFlags.Equipment) != 0 ? string.Format(CultureInfo.InvariantCulture, "the cell in its APC is down to {0:0} %", apc.CellPercent) : null;
        }

        public string About(string room)
        {
            if (_read(room) is not { } apc) return null;
            if (!apc.IsAnswering) return "Its APC doesn't answer: it is broken, has no cell, or has an empty one and no grid.";
            string breakers = !apc.IsMainOn ? "the main breaker is off" : apc.Off == ApcControlFlags.None ? "its breakers are on" : $"breakers that are off: {Names(apc.Off)}";
            string shed = apc.IsMainOn && apc.Shed != ApcControlFlags.None ? $"; cut because the cell is low: {Names(apc.Shed)}" : string.Empty;
            string supply = !apc.IsMainOn ? string.Empty
                : string.Format(CultureInfo.InvariantCulture, "; the room draws {0:0.0} kW, {1}", apc.LoadKw, apc.ShortKw > 0f ? "which the cell pays for, as the grid gives too little" : "from the grid");
            return $"Its APC: {breakers}{shed}; cell {Cell(apc)}{supply}.";
        }

        private static string Names(ApcControlFlags channels) =>
            string.Join(", ", Channels.Where(channel => (channels & channel.Channel) != 0).Select(channel => channel.Name));

        private static string Cell(StationAiApcReading apc)
        {
            string percent = string.Format(CultureInfo.InvariantCulture, "{0:0} %", apc.CellPercent);
            return !apc.IsMainOn || apc.ShortKw <= 0f ? percent : $"{percent}, {StationAiText.Lasting(60d * apc.CellKwh / apc.ShortKw)} left";
        }
    }
}
