using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Director
{
    /// <summary>One storyteller's numbers (event-director.md §6). Seconds, and tension from 0 to 100.</summary>
    public sealed class StorytellerRules
    {
        private static readonly StorytellerRules CentralCommand = new()
        {
            MinGap = 150f, MaxGap = 240f, LongestBuildUp = 420f, PeakTension = 60f, CalmTension = 20f, HoldTension = 80f,
            Rest = 240f, RestLessPerWave = 30f, ShortestRest = 120f, Largest = StationEventSize.Large,
        };

        private static readonly StorytellerRules Ian = new()
        {
            MinGap = 300f, MaxGap = 420f, LongestBuildUp = 600f, PeakTension = 45f, CalmTension = 15f, HoldTension = 65f,
            Rest = 360f, RestLessPerWave = 0f, ShortestRest = 360f, Largest = StationEventSize.Medium,
        };

        private static readonly StorytellerRules Honkmother = new()
        {
            HasWaves = false, FavoursTheIdle = false, MinGap = 60f, MaxGap = 480f, PeakTension = DirectorTuning.MaxTension,
            HoldTension = DirectorTuning.MaxTension, Largest = StationEventSize.Large,
        };

        private StorytellerRules()
        {
        }

        public bool HasWaves { get; private set; } = true;

        /// <summary>Whether it prefers events for the jobs that waited longest.</summary>
        public bool FavoursTheIdle { get; private set; } = true;

        public float MinGap { get; private set; }

        public float MaxGap { get; private set; }

        public float LongestBuildUp { get; private set; }

        /// <summary>Tension that is a peak by itself.</summary>
        public float PeakTension { get; private set; }

        /// <summary>Tension a recovery waits for.</summary>
        public float CalmTension { get; private set; }

        /// <summary>From here the crew is losing, and it holds back.</summary>
        public float HoldTension { get; private set; }

        /// <summary>Longest it holds back below maximum tension.</summary>
        public float LongestHold { get; private set; } = 360f;

        public float Rest { get; private set; }

        public float RestLessPerWave { get; private set; }

        public float ShortestRest { get; private set; }

        public StationEventSize Largest { get; private set; }

        public static StorytellerRules For(Storyteller storyteller) => storyteller switch
        {
            Storyteller.Ian => Ian,
            Storyteller.Honkmother => Honkmother,
            _ => CentralCommand,
        };

        public float RestAfter(int wave) => Mathf.Max(ShortestRest, Rest - (RestLessPerWave * (wave - 1)));
    }
}
