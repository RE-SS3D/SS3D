namespace SS3D.Systems.Rounds
{
    /// <summary>The time of day on the station (/tg/ <c>station_time</c>): every round begins at noon.</summary>
    public static class StationClock
    {
        private const int StartMinutes = 12 * 60;
        private const int DayMinutes = 24 * 60;

        /// <summary>The time, as 12:34, this many seconds into the round.</summary>
        public static string At(int roundSeconds)
        {
            int minutes = (StartMinutes + (roundSeconds / 60)) % DayMinutes;
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }
    }
}
