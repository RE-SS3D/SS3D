using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Health;

namespace EditorTests
{
    /// <summary>What a choke does to a breath (health.md §2): the health tick's numbers with a <see cref="ChokeModifier"/> on the body.</summary>
    public class ChokeTests
    {
        private static readonly OrganState[] Healthy =
        {
            OrganState.Default(OrganType.Heart), OrganState.Default(OrganType.LeftLung), OrganState.Default(OrganType.RightLung),
            OrganState.Default(OrganType.Liver), OrganState.Default(OrganType.Brain),
        };

        [TestCase(1f)]
        [TestCase(0f)]
        public void SomeoneChokedPassesOutInHalfAMinute_WhateverTheyBreathe(float air)
        {
            List<IHealthEffectModifier> choke = new() { new ChokeModifier(null) };
            SystemicPools pools = SystemicPools.Default;
            int ticks = 0;
            while (pools.OxyDebt < HealthConstants.CriticalOxyDebt && ticks < 100)
            {
                pools = Tick(pools, choke, air);
                ticks++;
            }

            Assert.That(ticks * HealthConstants.TickIntervalSeconds, Is.InRange(30f, 33f));
        }

        [Test]
        public void LetGo_TheyGetTheirBreathBack()
        {
            SystemicPools pools = new() { BloodVolumeRatio = 1f, OxyDebt = 0.5f };
            Assert.Greater(Tick(pools, new List<IHealthEffectModifier> { new ChokeModifier(null) }, 1f).OxyDebt, 0.5f);
            Assert.Less(Tick(pools, new List<IHealthEffectModifier>(), 1f).OxyDebt, 0.5f);
        }

        [Test]
        public void ItBuildsAtTwiceTheRateOfHavingNoAir()
        {
            SystemicPools pools = new() { BloodVolumeRatio = 1f, OxyDebt = 0.2f };
            float airless = Tick(pools, new List<IHealthEffectModifier>(), 0f).OxyDebt - pools.OxyDebt;
            float choked = Tick(pools, new List<IHealthEffectModifier> { new ChokeModifier(null) }, 1f).OxyDebt - pools.OxyDebt;
            Assert.AreEqual(airless * 2f, choked, 1e-5f);
        }

        /// <summary>One health tick as <c>HumanHealthController.TickHealth</c> runs it.</summary>
        private static SystemicPools Tick(SystemicPools pools, List<IHealthEffectModifier> modifiers, float air)
        {
            ZoneDamageState[] zones = new ZoneDamageState[HealthConstants.ZoneCount];
            for (int i = 0; i < zones.Length; i++)
            {
                zones[i] = ZoneDamageState.Default;
            }

            pools = HealthSimulation.TickPools(pools, zones, Healthy, HealthSimulation.IsBreathStopped(modifiers) ? 0f : air);
            foreach (IHealthEffectModifier modifier in modifiers)
            {
                modifier.ApplyTick(ref pools, Healthy);
            }

            return pools;
        }
    }
}
