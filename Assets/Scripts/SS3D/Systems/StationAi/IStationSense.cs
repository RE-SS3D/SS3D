using System.Collections.Generic;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Something that tells the station AI about the station: one kind of equipment, one class (station-ai effort,
    /// Decision 3). It says only what that equipment would show, in words, and never names a hidden room.
    /// </summary>
    public interface IStationSense
    {
        /// <summary>How things stand now, one sentence each. Read afresh for every question, so it stays short.</summary>
        IEnumerable<string> Standing { get; }

        /// <summary>What changed since the last call. Called about once a second.</summary>
        IEnumerable<StationAiReport> Sense(double now);
    }

    /// <summary>News from the station's equipment.</summary>
    public readonly struct StationAiReport
    {
        public StationAiReport(string text, bool isDanger)
        {
            Text = text;
            IsDanger = isDanger;
        }

        public string Text { get; }

        /// <summary>It should think about this at once, though nobody spoke to it.</summary>
        public bool IsDanger { get; }
    }
}
