using NUnit.Framework;
using SS3D.Systems.Health;

namespace EditorTests
{
    // Guards: only blunt damage counts to a corpse's burst, and only heat still on the body, never the cold's burn, to its ash (health §4).
    public class CorpseRuinTests
    {
        [Test]
        public void Blunt_AddsUpOverTheZones_WithoutBulletsAndBlades()
        {
            ZoneDamageState[] zones = Zones();
            HealthSimulation.AddBrute(ref zones[0], 100f, BruteType.Blunt);
            HealthSimulation.AddBrute(ref zones[1], 50f, BruteType.Blunt);
            HealthSimulation.AddBrute(ref zones[1], 500f, BruteType.Piercing);
            HealthSimulation.AddBrute(ref zones[1], 500f, BruteType.Slash);

            Assert.AreEqual(150f, CorpseRuin.Blunt(zones), 0.01f);
        }

        [Test]
        public void Heat_IsNoMoreThanTheBurnLeftOnTheBody()
        {
            ZoneDamageState[] zones = Zones();
            CorpseRuin ruin = new();
            zones[0].Burn = 80f;
            ruin.AddHeat(50f, zones);
            Assert.AreEqual(50f, ruin.Heat, "30 of it was cold");

            zones[0].Burn = 10f;
            ruin.AddHeat(0f, zones);
            Assert.AreEqual(10f, ruin.Heat, "The rest was treated");
        }

        [Test]
        public void SpaceBurnsWithoutHeat_AndAFireWithNothingElse()
        {
            HealthEnvironmentState space = HealthEnvironmentExposure.FromVacuumCell(2.7f, 0f);
            Assert.Greater(HealthEnvironmentExposure.EnvironmentalBurnDamage(space.TemperatureKelvin, space.BurnIntensity), 0f);
            Assert.AreEqual(0f, HealthEnvironmentExposure.HeatBurnDamage(space));

            HealthEnvironmentState fire = HealthEnvironmentExposure.FromVacuumCell(500f, 1f);
            Assert.AreEqual(HealthEnvironmentExposure.EnvironmentalBurnDamage(500f, 1f), HealthEnvironmentExposure.HeatBurnDamage(fire));
        }

        private static ZoneDamageState[] Zones() => new ZoneDamageState[HealthConstants.ZoneCount];
    }
}
