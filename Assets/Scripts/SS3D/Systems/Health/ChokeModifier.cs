using SS3D.Systems.Entities;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Someone has this body by the neck (health.md §2): it breathes nothing, whatever the air is and tank or no tank, and its
    /// oxygen debt builds at twice the rate of having no air. The hold registers it for as long as the choke lasts (<c>BodyGrab</c>).
    /// </summary>
    public sealed class ChokeModifier : IHealthEffectModifier
    {
        private readonly HumanHealthController _body;

        public ChokeModifier(HumanHealthController body) => _body = body;

        public bool StopsBreath => !EntityInvincibility.IsInvincible(_body);

        /// <summary>The breath it stops is one share of the debt, by the tick itself; this is the other.</summary>
        public void ApplyTick(ref SystemicPools pools, OrganState[] organs)
        {
            if (StopsBreath)
            {
                pools.OxyDebt += HealthConstants.BaseOxygenDemand;
            }
        }
    }
}
