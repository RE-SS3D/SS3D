namespace SS3D.Systems.Health
{
    /// <summary>
    /// Per-tick deltas on organ function and systemic pools from downstream systems (virology, chemistry, stamina overdraw).
    /// </summary>
    public interface IHealthEffectModifier
    {
        /// <summary>The liver clears no toxin while this is true (plasma in the blood).</summary>
        bool StopsToxinRecovery => false;

        /// <summary>How drunk it makes the body, on /tg/'s scale (<see cref="Drunkenness"/>).</summary>
        float Drunk => 0f;

        /// <summary>The body is out cold from it, with nothing wrong with its brain.</summary>
        bool PassedOut => false;

        void ApplyTick(ref SystemicPools pools, OrganState[] organs);
    }
}
