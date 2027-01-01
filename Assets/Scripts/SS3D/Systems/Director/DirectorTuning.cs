using SS3D.Systems.Rounds;

namespace SS3D.Systems.Director
{
    /// <summary>
    /// Every number the event director is tuned with (2026-12_event-director.md, Starting numbers); each storyteller's own are
    /// in <see cref="StorytellerRules"/>. Seconds unless it says otherwise. First guesses, to be tuned from shadow logs.
    /// </summary>
    public static class DirectorTuning
    {
        public const float MaxTension = 100f;

        // Tension: the first three are divided by the living crew.
        public const float CriticalWeight = 100f;
        public const float DownedWeight = 60f;
        public const float DangerousAirWeight = 50f;
        public const float HostileWeight = 8f;
        public const float HostileCap = 40f;
        public const float UnpoweredDepartmentWeight = 5f;
        public const float UnpoweredDepartmentCap = 25f;

        /// <summary>A death weighs as someone critical, less and less over this long.</summary>
        public const float DeathFade = 300f;

        /// <summary>Metres from crew within which a hostile creature counts.</summary>
        public const float HostileRange = 12f;

        public const float SettlingIn = 300f;

        /// <summary>The round timer's last stretch counts as a called shuttle.</summary>
        public const float LastStretch = 300f;

        /// <summary>A peak with nothing left to start and nothing running ends after this.</summary>
        public const float PeakPatience = 120f;

        public const int MediumsPerPeak = 2;
        public const int LargeFromWave = 2;

        /// <summary>Fewer living crew than this get small events only, at <see cref="SmallCrewGap"/> times the gap.</summary>
        public const int SmallCrew = 3;
        public const float SmallCrewGap = 2f;
        public const int LargeEventCrew = 6;

        /// <summary>From the choice to the start: the time an admin has to cancel it.</summary>
        public const float Warning = 30f;

        /// <summary>An event nobody fixes stops occupying its system after this.</summary>
        public const float LongestOccupation = 600f;

        /// <summary>Wait after nothing could be picked.</summary>
        public const float RetryGap = 15f;

        /// <summary>An event that found no target isn't tried again for this long.</summary>
        public const float NoTargetRest = 120f;

        public const float TensionLineGap = 60f;

        /// <summary>An event stays in the draw while its jobs waited at least this share of the longest wait.</summary>
        public const float WaitShare = 0.75f;

        /// <summary>What an event that never starts adds to the tension in shadow mode, while it would have lasted.</summary>
        public static float NominalTension(StationEventSize size) => size switch
        {
            StationEventSize.Large => 50f,
            StationEventSize.Medium => 30f,
            _ => 8f,
        };

        /// <summary>How long it would have lasted.</summary>
        public static float NominalSeconds(StationEventSize size) => size switch
        {
            StationEventSize.Large => 360f,
            StationEventSize.Medium => 300f,
            _ => 180f,
        };

        public static float GapFactor(EventFrequency frequency) => frequency switch
        {
            EventFrequency.Rare => 1.5f,
            EventFrequency.Frequent => 0.65f,
            _ => 1f,
        };
    }
}
