using NUnit.Framework;
using SS3D.Systems.Health;

namespace EditorTests
{
    /// <summary>
    /// <see cref="HealthSimulation.WithPool"/>, the outright pool setter behind the <c>blood</c> command and the admin inspector:
    /// it sets one pool, leaves the others, and keeps each in its range.
    /// </summary>
    public class SystemicPoolSetTests
    {
        [Test]
        public void SettingOnePoolLeavesTheOthers()
        {
            SystemicPools pools = new() { BloodVolumeRatio = 0.9f, OxyDebt = 0.2f, ToxinConcentration = 0.3f };

            SystemicPools set = HealthSimulation.WithPool(pools, SystemicPool.Toxin, 0.6f);

            Assert.AreEqual(0.6f, set.ToxinConcentration, 1e-6f);
            Assert.AreEqual(0.9f, set.BloodVolumeRatio, 1e-6f);
            Assert.AreEqual(0.2f, set.OxyDebt, 1e-6f);
        }

        [TestCase(SystemicPool.Blood, 1.5f, 1f)]
        [TestCase(SystemicPool.Blood, -0.5f, 0f)]
        [TestCase(SystemicPool.OxyDebt, 1.5f, 1.5f)]
        [TestCase(SystemicPool.OxyDebt, -1f, 0f)]
        [TestCase(SystemicPool.Toxin, 2f, 2f)]
        [TestCase(SystemicPool.Toxin, -1f, 0f)]
        public void EachPoolKeepsItsRange(SystemicPool pool, float value, float expected)
        {
            SystemicPools set = HealthSimulation.WithPool(SystemicPools.Default, pool, value);

            float actual = pool switch
            {
                SystemicPool.Blood => set.BloodVolumeRatio,
                SystemicPool.OxyDebt => set.OxyDebt,
                _ => set.ToxinConcentration,
            };
            Assert.AreEqual(expected, actual, 1e-6f);
        }
    }
}
