using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;

namespace EditorTests
{
    public class ArmorSimulationTests
    {
        private static ArmorProfile TestProfile => new()
        {
            BruteAbsorption = 5f,
            BurnAbsorption = 3f,
            MaxIntegrity = 10f,
            CoveredZones = BodyZoneMask.Chest,
        };

        [Test]
        public void FullyAbsorbsDamageBelowAbsorptionValue()
        {
            (float remainingBrute, float remainingBurn, float integrityLoss) =
                ArmorSimulation.ResolveAbsorption(TestProfile, currentIntegrity: 10f, incomingBrute: 3f, incomingBurn: 1f);

            Assert.AreEqual(0f, remainingBrute);
            Assert.AreEqual(0f, remainingBurn);
            Assert.AreEqual(4f, integrityLoss);
        }

        [Test]
        public void OverflowDamagePassesThroughAfterAbsorption()
        {
            (float remainingBrute, float remainingBurn, float integrityLoss) =
                ArmorSimulation.ResolveAbsorption(TestProfile, currentIntegrity: 10f, incomingBrute: 12f, incomingBurn: 5f);

            Assert.AreEqual(7f, remainingBrute);
            Assert.AreEqual(2f, remainingBurn);
            Assert.AreEqual(8f, integrityLoss);
        }

        [Test]
        public void IntegrityDepletesByAbsorbedAmountNotIncomingAmount()
        {
            (_, _, float integrityLoss) =
                ArmorSimulation.ResolveAbsorption(TestProfile, currentIntegrity: 10f, incomingBrute: 100f, incomingBurn: 0f);

            Assert.AreEqual(5f, integrityLoss);
        }

        [Test]
        public void FinalHitScalesAbsorptionDownToRemainingIntegrityInsteadOfGoingNegative()
        {
            (float remainingBrute, float remainingBurn, float integrityLoss) =
                ArmorSimulation.ResolveAbsorption(TestProfile, currentIntegrity: 6f, incomingBrute: 10f, incomingBurn: 10f);

            Assert.AreEqual(6.25f, remainingBrute, 0.001f);
            Assert.AreEqual(7.75f, remainingBurn, 0.001f);
            Assert.AreEqual(6f, integrityLoss, 0.001f);
        }

        [Test]
        public void DepletedArmorPassesDamageThroughUntouched()
        {
            (float remainingBrute, float remainingBurn, float integrityLoss) =
                ArmorSimulation.ResolveAbsorption(TestProfile, currentIntegrity: 0f, incomingBrute: 8f, incomingBurn: 2f);

            Assert.AreEqual(8f, remainingBrute);
            Assert.AreEqual(2f, remainingBurn);
            Assert.AreEqual(0f, integrityLoss);
        }

        [Test]
        public void LayerRankPutsTheSuitOutsideTheJumpsuit()
        {
            Assert.Less(ArmorSimulation.LayerRank(ContainerType.ExoSuit), ArmorSimulation.LayerRank(ContainerType.Jumpsuit));
            Assert.Less(ArmorSimulation.LayerRank(ContainerType.Head), ArmorSimulation.LayerRank(ContainerType.Jumpsuit));
        }

        [TestCase(6f, 0f)]
        [TestCase(10f, 0f)]
        [TestCase(15f, 5f)]
        [TestCase(18f, 8f)]
        public void OnlyDamageAboveTheThresholdWearsASeal(float damage, float expected)
        {
            Assert.AreEqual(expected, ArmorSimulation.SealWear(damage, threshold: 10f));
        }

        [TestCase(18f, 0f, BruteType.Piercing, 18f)]
        [TestCase(18f, 0f, BruteType.Blunt, 9f)]
        [TestCase(16f, 0f, BruteType.Slash, 8f)]
        [TestCase(0f, 24f, BruteType.Piercing, 12f)]
        [TestCase(10f, 20f, BruteType.Piercing, 20f)]
        public void ASealFeelsEachKindOfHitDifferently(float brute, float burn, BruteType type, float expected)
        {
            Assert.AreEqual(expected, ArmorSimulation.SealDamage(brute, burn, type), 0.001f);
        }
    }
}
