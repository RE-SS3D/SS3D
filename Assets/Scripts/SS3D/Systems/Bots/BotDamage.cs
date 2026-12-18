namespace SS3D.Systems.Bots
{
    /// <summary>How damaged a bot reads when examined (/tg/ <c>_bots.dm</c> <c>examine</c>).</summary>
    public enum BotDamage : byte
    {
        Pristine = 0,
        Loose = 1,
        VeryLoose = 2,
    }

    public static class BotDamageRules
    {
        /// <summary>Below 30 % health its parts look very loose.</summary>
        private const float VeryLooseLost = 0.7f;

        /// <param name="healthLost">The share of its health it has lost, 0 to 1.</param>
        public static BotDamage For(float healthLost)
        {
            if (healthLost <= 0f)
            {
                return BotDamage.Pristine;
            }

            return healthLost > VeryLooseLost ? BotDamage.VeryLoose : BotDamage.Loose;
        }

        public static string Describe(BotDamage damage) => damage switch
        {
            BotDamage.Loose => "Its parts look loose.",
            BotDamage.VeryLoose => "Its parts look very loose!",
            _ => "It is in pristine condition.",
        };
    }
}
