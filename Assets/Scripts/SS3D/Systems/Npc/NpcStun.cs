namespace SS3D.Systems.Npc
{
    /// <summary>
    /// A creature's stamina and stun (npcs.md §2): a hit that would knock a person down, or one that empties the pool,
    /// stuns it; right after a stun it can't be stunned again for <see cref="ImmunitySeconds"/>. Pure, for EditMode.
    /// </summary>
    public struct NpcStun
    {
        /// <summary>How long an emptied pool stuns, with no knockdown on the hit.</summary>
        public const float EmptyPoolStunSeconds = 5f;

        public const float ImmunitySeconds = 3f;

        /// <summary>Stamina back per second, once <see cref="RegenDelay"/> has passed without a stamina hit.</summary>
        public const float RegenPerSecond = 10f;

        public const float RegenDelay = 3f;

        public float Stamina;
        public float MaxStamina;
        public float StunnedUntil;
        public float ImmuneUntil;
        public float LastStaminaHit;

        public static NpcStun Full(float maxStamina) =>
            new() { Stamina = maxStamina, MaxStamina = maxStamina, StunnedUntil = float.NegativeInfinity,
                ImmuneUntil = float.NegativeInfinity, LastStaminaHit = float.NegativeInfinity };

        public readonly bool IsStunned(float now) => now < StunnedUntil;

        /// <summary>Takes a hit at <paramref name="now"/>. Returns whether it started a stun.</summary>
        public bool ApplyHit(float staminaDamage, float knockdownSeconds, float now)
        {
            if (staminaDamage > 0f)
            {
                Stamina = System.Math.Max(0f, Stamina - staminaDamage);
                LastStaminaHit = now;
            }

            if (IsStunned(now) || now < ImmuneUntil)
            {
                return false;
            }

            float seconds = knockdownSeconds > 0f ? knockdownSeconds : Stamina <= 0f ? EmptyPoolStunSeconds : 0f;
            if (seconds <= 0f)
            {
                return false;
            }

            StunnedUntil = now + seconds;
            ImmuneUntil = StunnedUntil + ImmunitySeconds;
            return true;
        }

        public void Tick(float now, float deltaTime)
        {
            if (now - LastStaminaHit >= RegenDelay && Stamina < MaxStamina)
            {
                Stamina = System.Math.Min(MaxStamina, Stamina + (RegenPerSecond * deltaTime));
            }
        }
    }
}
