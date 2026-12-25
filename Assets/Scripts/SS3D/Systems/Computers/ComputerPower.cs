namespace SS3D.Systems.Computers
{
    /// <summary>What a device draws from its cell (pda.md §2), by /tg/'s <c>computer_power.dm</c>.</summary>
    public static class ComputerPower
    {
        public const float BaseWatts = 2f;
        public const float LightFactor = 1.1f;

        private const float JoulesPerKwh = 3_600_000f;

        /// <summary>The draw of a device that is on, with <paramref name="openApp"/> on its screen (null: the home page).</summary>
        public static float Watts(bool light, ComputerAppDefinition openApp) =>
            (light ? BaseWatts * LightFactor : BaseWatts) + (openApp != null ? openApp.Watts : 0f);

        public static float Kwh(float watts, float seconds) => watts * seconds / JoulesPerKwh;
    }
}
