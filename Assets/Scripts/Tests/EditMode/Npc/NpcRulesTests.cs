using NUnit.Framework;
using SS3D.Systems.Health;
using SS3D.Systems.Npc;

namespace EditorTests.Npc
{
    public class NpcRulesTests
    {
        [Test]
        public void AKnockdownStunsForItsLengthThenGivesImmunity()
        {
            NpcStun stun = NpcStun.Full(100f);
            Assert.IsTrue(stun.ApplyHit(6.5f, 2f, now: 10f));
            Assert.IsTrue(stun.IsStunned(11.9f));
            Assert.IsFalse(stun.IsStunned(12.1f));

            // Within 3 s of the stun ending, another taser shot doesn't stun again.
            Assert.IsFalse(stun.ApplyHit(6.5f, 2f, now: 13f));
            Assert.IsFalse(stun.IsStunned(13.5f));
            Assert.IsTrue(stun.ApplyHit(6.5f, 2f, now: 15.1f));
        }

        [Test]
        public void AnEmptiedPoolStunsWithoutAKnockdown()
        {
            NpcStun stun = NpcStun.Full(100f);
            Assert.IsFalse(stun.ApplyHit(60f, 0f, now: 0f));
            Assert.IsTrue(stun.ApplyHit(60f, 0f, now: 1f));
            Assert.IsTrue(stun.IsStunned(1f + NpcStun.EmptyPoolStunSeconds - 0.1f));
        }

        [Test]
        public void StaminaComesBackOnlyAfterTheDelay()
        {
            NpcStun stun = NpcStun.Full(100f);
            stun.ApplyHit(50f, 0f, now: 0f);
            stun.Tick(now: 2f, deltaTime: 1f);
            Assert.AreEqual(50f, stun.Stamina);
            stun.Tick(now: 3f, deltaTime: 1f);
            Assert.AreEqual(60f, stun.Stamina, 1e-4f);
        }

        [Test]
        public void HealthBandsMatchExamine()
        {
            Assert.AreEqual(NpcHealthBand.Unhurt, NpcHealthBands.For(40f, 40f));
            Assert.AreEqual(NpcHealthBand.Hurt, NpcHealthBands.For(20f, 40f));
            Assert.AreEqual(NpcHealthBand.BadlyHurt, NpcHealthBands.For(19f, 40f));
            Assert.AreEqual(NpcHealthBand.Dead, NpcHealthBands.For(0f, 40f));
        }

        [Test]
        public void OnlyConsciousPeopleUpOrDownedAreTargets()
        {
            Assert.IsTrue(NpcPerception.IsValidTarget(HealthState.Healthy, conscious: true));
            Assert.IsTrue(NpcPerception.IsValidTarget(HealthState.Downed, conscious: true));
            Assert.IsFalse(NpcPerception.IsValidTarget(HealthState.Critical, conscious: true));
            Assert.IsFalse(NpcPerception.IsValidTarget(HealthState.CardiacArrest, conscious: false));
            Assert.IsFalse(NpcPerception.IsValidTarget(HealthState.Dead, conscious: false));
            Assert.IsFalse(NpcPerception.IsValidTarget(HealthState.Healthy, conscious: false));
        }

        [Test]
        public void BitesLandOnChestAndLimbsNeverTheHead()
        {
            int chest = 0;
            System.Random random = new(7);
            for (int i = 0; i < 10000; i++)
            {
                BodyZone zone = NpcBiteZones.Pick(random.NextDouble());
                Assert.AreNotEqual(BodyZone.Head, zone);
                Assert.AreNotEqual(BodyZone.Groin, zone);
                chest += zone == BodyZone.Chest ? 1 : 0;
            }

            Assert.AreEqual(0.40, chest / 10000.0, 0.02);
        }
    }
}
