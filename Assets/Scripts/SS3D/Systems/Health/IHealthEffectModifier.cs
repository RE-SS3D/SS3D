namespace SS3D.Systems.Health
{
    /// <summary>
    /// Per-tick deltas on organ function and systemic pools from downstream systems (virology, chemistry, stamina overdraw).
    /// </summary>
    public interface IHealthEffectModifier
    {
        /// <summary>The liver clears no toxin while this is true (plasma in the blood).</summary>
        bool StopsToxinRecovery => false;

        void ApplyTick(ref SystemicPools pools, OrganState[] organs);
    }
}
