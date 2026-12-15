using NUnit.Framework;
using SS3D.Systems.Health;
using SS3D.Systems.Health.Interactions;

namespace EditorTests
{
    /// <summary>
    /// One dressing interaction heals the damage its patch names: the burn patch burn, the brute patch brute (health.md §6).
    /// The live heal on a body is <c>MedicalScenarios.BrutePatch_HealsTheZone_AndIsUsedUp</c>; the prefabs' kinds are
    /// <c>DressingKindAuditTests</c>.
    /// </summary>
    public sealed class DressingTests
    {
        private static readonly ZoneDamageState Hurt = new() { Brute = 30f, Burn = 12f };

        [Test]
        public void EachKindReadsItsOwnDamageOnTheZone()
        {
            Assert.AreEqual(30f, DressingInteraction.DamageOn(DressingKind.Brute, Hurt));
            Assert.AreEqual(12f, DressingInteraction.DamageOn(DressingKind.Burn, Hurt));
        }

        [Test]
        public void NothingOfItsKindAnywhereMeansNothingToOffer()
        {
            HealthSnapshot burntOnly = new() { WorstZoneBrute = 0f, WorstZoneBurn = 20f };

            Assert.AreEqual(0f, DressingInteraction.WorstOn(DressingKind.Brute, burntOnly), "a brute patch has nothing to heal");
            Assert.AreEqual(20f, DressingInteraction.WorstOn(DressingKind.Burn, burntOnly));
        }

        [Test]
        public void EachKindHealsItsOwnAmount()
        {
            Assert.AreEqual(HealthConstants.BrutePatchHealAmount, DressingInteraction.HealOf(DressingKind.Brute));
            Assert.AreEqual(HealthConstants.BurnDressingHealAmount, DressingInteraction.HealOf(DressingKind.Burn));
        }

        [Test]
        public void EachKindHasItsOwnMenuName()
        {
            Assert.AreEqual("Apply brute patch", DressingInteraction.NameOf(DressingKind.Brute));
            Assert.AreEqual("Apply burn dressing", DressingInteraction.NameOf(DressingKind.Burn), "the burn patch keeps its name");
        }

        [Test]
        public void BurnIsTheKindAPatchSavedBeforeTheFieldReads()
        {
            Assert.AreEqual(0, (int)DressingKind.Burn, "the burn patch was saved before the field existed");
        }
    }
}
