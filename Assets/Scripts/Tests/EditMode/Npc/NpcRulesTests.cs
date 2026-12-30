using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using SS3D.Systems.Npc;
using System.Collections.Generic;
using UnityEditor;
using SS3D.Systems.Tile;
using SS3D.Systems.Vision;
using UnityEngine;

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
            NpcBiteZoneWeight[] zones = NpcBiteZones.CarpSpread();
            for (int i = 0; i < 10000; i++)
            {
                BodyZone zone = NpcBiteZones.Pick(zones, random.NextDouble());
                Assert.AreNotEqual(BodyZone.Head, zone);
                Assert.AreNotEqual(BodyZone.Groin, zone);
                chest += zone == BodyZone.Chest ? 1 : 0;
            }

            Assert.AreEqual(0.40, chest / 10000.0, 0.02);
        }
    
        [Test]
        public void AHostileRatBitesAStandingPersonsLegs_AndAnyButTheHeadWhenDowned()
        {
            NpcProfile hostile = Profile("HostileRatGrey");
            System.Random random = new(7);
            int chest = 0;
            for (int i = 0; i < 10000; i++)
            {
                BodyZone standing = NpcBiteZones.Pick(hostile.BiteZones, random.NextDouble());
                Assert.That(standing, Is.EqualTo(BodyZone.LeftLeg).Or.EqualTo(BodyZone.RightLeg));
                BodyZone downed = NpcBiteZones.Pick(hostile.DownedBiteZones, random.NextDouble());
                Assert.AreNotEqual(BodyZone.Head, downed);
                chest += downed == BodyZone.Chest ? 1 : 0;
            }

            Assert.AreEqual(0.40, chest / 10000.0, 0.02, "chest 40 / arms 30 / legs 30 on someone Downed");
            Assert.AreEqual(BodyZone.Chest, NpcBiteZones.Pick(Profile("SpaceCarp", "SpaceCarp").BiteZones, 0.1), "the carp's spread is unchanged");
        }

        [Test]
        public void ARatDiesToOneFistOrTwoBatons_AHostileRatTakesMore()
        {
            NpcProfile rat = Profile("RatGrey");
            NpcProfile hostile = Profile("HostileRatGrey");
            Assert.LessOrEqual(rat.MaxHealth, MeleeWeaponProfile.Fists.BruteDamage, "one punch");
            Assert.Greater(rat.MaxHealth, MeleeWeaponProfile.StunBaton.BruteDamage, "one baton hit leaves it alive");
            Assert.LessOrEqual(rat.MaxHealth, 2f * MeleeWeaponProfile.StunBaton.BruteDamage, "two kill it");
            Assert.AreEqual(24f, hostile.MaxHealth);
            Assert.AreEqual(8f, hostile.Bite.BruteDamage);
            Assert.AreEqual(BruteType.Slash, hostile.Bite.BruteType);
        }

        [Test]
        public void OnlyHostilesCountTowardTheCap()
        {
            Assert.IsTrue(NpcSubSystem.CountsTowardCap(Profile("SpaceCarp", "SpaceCarp")));
            Assert.IsTrue(NpcSubSystem.CountsTowardCap(Profile("HostileRatGrey")));
            Assert.IsTrue(NpcSubSystem.CountsTowardCap(Profile("HostileRatBrown")));
            Assert.IsFalse(NpcSubSystem.CountsTowardCap(Profile("RatGrey")));
            Assert.IsFalse(NpcSubSystem.CountsTowardCap(Profile("RatBrown")));
            Assert.IsFalse(NpcSubSystem.CountsTowardCap(Profile("Ian", "Corgi")));
            Assert.IsFalse(NpcSubSystem.CountsTowardCap(Profile("Corgi", "Corgi")));
            Assert.IsFalse(NpcSubSystem.CountsTowardCap(null));
        }

        [Test]
        public void BotsHaveTheirOwnCap_ApartFromTheHostiles()
        {
            NpcProfile bot = AssetDatabase.LoadAssetAtPath<NpcProfile>(
                "Assets/Content/WorldObjects/Entities/Silicon/Cleanbot/CleanbotProfile.asset");
            NpcProfile carp = Profile("SpaceCarp", "SpaceCarp");

            Assert.IsTrue(NpcSubSystem.HasRoomFor(bot, NpcSubSystem.MaxLiving, NpcSubSystem.MaxLivingBots - 1), "hostiles take no bot's place");
            Assert.IsFalse(NpcSubSystem.HasRoomFor(bot, 0, NpcSubSystem.MaxLivingBots));
            Assert.IsTrue(NpcSubSystem.HasRoomFor(carp, NpcSubSystem.MaxLiving - 1, NpcSubSystem.MaxLivingBots), "nor bots a hostile's");
            Assert.IsFalse(NpcSubSystem.HasRoomFor(carp, NpcSubSystem.MaxLiving, 0));
            Assert.IsTrue(NpcSubSystem.HasRoomFor(Profile("Ian", "Corgi"), NpcSubSystem.MaxLiving, NpcSubSystem.MaxLivingBots), "a pet counts for neither");
        }

        [Test]
        public void ABotNobodyIsNear_TakesFewerTurns_AndACreatureNone()
        {
            Assert.AreEqual(1u, NpcSubSystem.StrideOf(isDead: false, isDriven: false, staysAwake: true, anyoneNear: true));
            Assert.AreEqual(NpcSubSystem.UnwatchedStride, NpcSubSystem.StrideOf(isDead: false, isDriven: false, staysAwake: true, anyoneNear: false));
            Assert.AreEqual(1u, NpcSubSystem.StrideOf(isDead: false, isDriven: true, staysAwake: true, anyoneNear: false), "a player in it");
            Assert.AreEqual(1u, NpcSubSystem.StrideOf(isDead: true, isDriven: false, staysAwake: false, anyoneNear: false), "a corpse");
            Assert.AreEqual(0u, NpcSubSystem.StrideOf(isDead: false, isDriven: false, staysAwake: false, anyoneNear: false), "asleep");
        }

        [Test]
        public void ABotTakesEveryTurn_AsFarAsAnyoneSees()
        {
            Assert.That(NpcSubSystem.NearRangeOf(staysAwake: true), Is.GreaterThanOrEqualTo(VisionSubSystem.ViewRange));
            Assert.AreEqual(NpcSubSystem.SleepRange, NpcSubSystem.NearRangeOf(staysAwake: false));
        }

        [Test]
        public void EachRatColourTurnsIntoItsOwnDeadRat_AHostileRatStaysACorpse()
        {
            Assert.AreEqual("DeadRatGrey", Profile("RatGrey").CorpseItem.name);
            Assert.AreEqual("DeadRatBrown", Profile("RatBrown").CorpseItem.name);
            Assert.IsNull(Profile("HostileRatGrey").CorpseItem);
            Assert.IsFalse(Profile("RatGrey").Solid, "people walk over a rat");
            Assert.IsTrue(Profile("HostileRatGrey").Solid);
        }

        private static NpcProfile Profile(string name, string folder = "Rat")
        {
            NpcProfile profile = AssetDatabase.LoadAssetAtPath<NpcProfile>(
                $"Assets/Content/WorldObjects/Entities/Fauna/{folder}/{name}Profile.asset");
            Assert.IsNotNull(profile, name);
            return profile;
        }

        [Test]
        public void BadAirTakesItsRateEverySecond_GoodAirNothing_AnAirlessCreatureNothing()
        {
            NpcAirExposure walker = new(1.6f);
            bool dangerous = true;
            Assert.AreEqual(0f, walker.Tick(0f, () => dangerous), "the first read only sets the rhythm");
            Assert.AreEqual(0f, walker.Tick(0.5f, () => dangerous), "not due yet");
            Assert.AreEqual(1.6f, walker.Tick(1f, () => dangerous), 0.0001f);
            dangerous = false;
            Assert.AreEqual(0f, walker.Tick(2f, () => dangerous));
            dangerous = true;
            Assert.AreEqual(1.6f, walker.Tick(3f, () => dangerous), 0.0001f);

            // Ian at 32 in vacuum lasts about 20 s (npcs.md §8).
            NpcAirExposure ian = new(1.6f);
            float lost = 0f;
            for (int second = 0; second <= 20; second++)
            {
                lost += ian.Tick(second, () => true);
            }

            Assert.AreEqual(32f, lost, 0.01f);
            Assert.AreEqual(0f, new NpcAirExposure(0f).Tick(5f, () => true), "a carp needs no air");

            NpcAirExposure carp = new(0f);
            Assert.AreEqual(0f, carp.Tick(0f, () => true, () => 2.5f), "the first read only sets the rhythm");
            Assert.AreEqual(2.5f, carp.Tick(1f, () => true, () => 2.5f), 0.0001f, "but a gas fire burns it");
            Assert.AreEqual(0f, carp.Tick(2f, () => true, () => 0f), "and bad air alone doesn't");
        }

        [Test]
        public void FootprintsSkipCreaturesDeadOrAlive_AndBlockLooseFurniture()
        {
            GameObject corpse = new("Corpse", typeof(FakeCreature));
            GameObject crate = new("Crate");
            try
            {
                corpse.GetComponent<FakeCreature>().Dead = true;
                Assert.IsFalse(NpcFootprints.Blocks(corpse.transform), "a corpse blocks nothing (npcs.md §2)");
                corpse.GetComponent<FakeCreature>().Dead = false;
                Assert.IsFalse(NpcFootprints.Blocks(corpse.transform), "a living one is kept off by NpcCrowd");
                Assert.IsTrue(NpcFootprints.Blocks(crate.transform));
            }
            finally
            {
                Object.DestroyImmediate(corpse);
                Object.DestroyImmediate(crate);
            }
        }

        [Test]
        public void AFootprintCoversTheTilesItStandsOn()
        {
            HashSet<TileCoord> cells = new();
            NpcFootprints.AddCells(new Bounds(new Vector3(3f, 0.9f, 2f), new Vector3(0.8f, 1.8f, 0.6f)), cells);
            CollectionAssert.AreEquivalent(new[] { new TileCoord(0, 3, 2) }, cells, "a locker on its tile");

            cells.Clear();
            NpcFootprints.AddCells(new Bounds(new Vector3(3.5f, 0.9f, 2f), new Vector3(0.8f, 1.8f, 0.6f)), cells);
            CollectionAssert.AreEquivalent(new[] { new TileCoord(0, 3, 2), new TileCoord(0, 4, 2) }, cells, "dragged halfway");
        }

        private sealed class FakeCreature : MonoBehaviour, ICreatureHealth
        {
            public bool Dead;

            public bool IsDead => Dead;

            public Transform Root => transform;

            public bool ServerApplyHit(in CreatureHit hit) => false;

            public void ServerApplyBlast(float force, Vector3 from)
            {
            }

            public bool CanBurn => false;

            public void ServerBurn(float amount)
            {
            }
        }
}
}
