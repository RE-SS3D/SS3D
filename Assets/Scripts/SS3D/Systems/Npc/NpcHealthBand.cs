namespace SS3D.Systems.Npc
{
    /// <summary>The four health lines examine shows for a creature (npcs.md §2), synced as one byte.</summary>
    public enum NpcHealthBand : byte
    {
        Unhurt = 0,
        Hurt = 1,
        BadlyHurt = 2,
        Dead = 3,
    }

    public static class NpcHealthBands
    {
        public static NpcHealthBand For(float health, float maxHealth)
        {
            if (health <= 0f)
            {
                return NpcHealthBand.Dead;
            }

            if (health >= maxHealth)
            {
                return NpcHealthBand.Unhurt;
            }

            return health >= maxHealth * 0.5f ? NpcHealthBand.Hurt : NpcHealthBand.BadlyHurt;
        }

        public static string Describe(NpcHealthBand band) => band switch
        {
            NpcHealthBand.Unhurt => "It looks unhurt.",
            NpcHealthBand.Hurt => "It looks hurt.",
            NpcHealthBand.BadlyHurt => "It looks badly hurt.",
            _ => "It's dead.",
        };
    }
}
