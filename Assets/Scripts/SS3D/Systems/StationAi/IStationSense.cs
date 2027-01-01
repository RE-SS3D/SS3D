using System.Collections.Generic;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Something that tells the station AI about the station: one kind of equipment, one class (station-ai effort,
    /// Decision 3). It says only what that equipment would show, in words, and never names a hidden room.
    /// </summary>
    public interface IStationSense
    {
        /// <summary>How things stand now, one sentence each. Read afresh for every question, so only what isn't normal, and briefly.</summary>
        IEnumerable<string> Standing { get; }

        /// <summary>What this equipment shows of one room when the AI looks there; null for nothing. Details belong here, not in <see cref="Standing"/>.</summary>
        string About(string room) => null;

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
