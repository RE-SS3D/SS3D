using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Supermatter;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EditorTests
{
    /// <summary>
    /// Radiation (health.md §2, supermatter-engine.plan.md <c>radiation</c>): the rad load against the liver, blisters,
    /// antitoxin, suit coverage, /tg/'s pulse through insulation and the crystal's threshold and chance.
    /// </summary>
    public sealed class RadiationTests
    {
        [Test]
        public void FullDose_BeatsTheLiver_ToAboutPointFourInFiveMinutes_ThenWearsOff()
        {
            var state = new RadiationState();
            var random = new System.Random(1);
            RadiationSimulation.Irradiate(ref state, RadiationSimulation.FullDose, random);
            Assert.IsTrue(state.IsIrradiated);

            SystemicPools pools = SystemicPools.Default;
            OrganState[] organs = HealthyOrgans();
            var zones = new ZoneDamageState[HealthConstants.ZoneCount];
            for (int second = 0; second < 300; second++)
                pools = Tick(pools, zones, organs, ref state, random);

            Assert.AreEqual(0.4f, pools.ToxinConcentration, 0.06f, "~0.4 after five untreated minutes");
            Assert.Less(pools.ToxinConcentration, HealthConstants.CriticalToxinConcentration);

            for (int second = 300; second < 601; second++)
                pools = Tick(pools, zones, organs, ref state, random);

            Assert.IsFalse(state.IsIrradiated, "worn off after ten minutes");
            for (int second = 0; second < 60; second++)
                pools = Tick(pools, zones, organs, ref state, random);

            Assert.AreEqual(0f, pools.ToxinConcentration, 1e-4f, "the liver clears it once the radiation is gone");
        }

        [Test]
        public void WithoutRadiation_TheLiverKeepsToxinAtZero()
        {
            var state = new RadiationState();
            Assert.AreEqual(0f, RadiationSimulation.ToxinIntake(state, 0.03f));
        }

        [Test]
        public void Blisters_EveryThirtyToSixtySeconds()
        {
            var state = new RadiationState();
            var random = new System.Random(7);
            RadiationSimulation.Irradiate(ref state, RadiationSimulation.FullDose, random);

            var blisters = new List<int>();
            for (int second = 1; second <= 300; second++)
            {
                if (RadiationSimulation.Tick(ref state, 1f, random))
                    blisters.Add(second);
            }

            Assert.GreaterOrEqual(blisters.Count, 4);
            Assert.LessOrEqual(blisters.Count, 10);
            Assert.GreaterOrEqual(blisters[0], 30);
            for (int i = 1; i < blisters.Count; i++)
            {
                int gap = blisters[i] - blisters[i - 1];
                Assert.That(gap, Is.InRange(30, 61));
            }
        }

        [Test]
        public void Antitoxin_TakesHalfADoseOff()
        {
            var state = new RadiationState();
            RadiationSimulation.Irradiate(ref state, RadiationSimulation.FullDose, new System.Random(1));
            RadiationSimulation.ApplyAntitoxin(ref state);
            Assert.AreEqual(0.5f, state.Load, 1e-5f);
            RadiationSimulation.ApplyAntitoxin(ref state);
            Assert.IsFalse(state.IsIrradiated);
        }

        [Test]
        public void Doses_AddUpToAFullDose()
        {
            var state = new RadiationState();
            var random = new System.Random(1);
            RadiationSimulation.Irradiate(ref state, RadiationSimulation.PulseDose, random);
            Assert.AreEqual(0.25f, state.Load, 1e-5f);
            for (int i = 0; i < 10; i++)
                RadiationSimulation.Irradiate(ref state, RadiationSimulation.PulseDose, random);

            Assert.AreEqual(RadiationSimulation.FullDose, state.Load, 1e-5f);
        }

        [Test]
        public void Protection_OnlyWhenAllSevenZonesAreCovered()
        {
            BodyZoneMask suit = BodyZoneMask.Chest | BodyZoneMask.Groin | BodyZoneMask.LeftArm | BodyZoneMask.RightArm
                | BodyZoneMask.LeftLeg | BodyZoneMask.RightLeg;
            Assert.IsFalse(RadiationSimulation.IsFullyProtected(suit), "suit alone");
            Assert.IsFalse(RadiationSimulation.IsFullyProtected(BodyZoneMask.Head), "hood alone");
            Assert.IsTrue(RadiationSimulation.IsFullyProtected(suit | BodyZoneMask.Head), "suit and hood");
        }

        [Test]
        public void Line_MultipliesInsulation_PastTheSource_IncludingTheTarget()
        {
            var walls = new Dictionary<Vector2Int, float>
            {
                [new Vector2Int(0, 0)] = 0.1f, // the source's own tile never counts
                [new Vector2Int(2, 0)] = TileOccupancyEvaluator.WindowRadiationInsulation,
                [new Vector2Int(4, 0)] = TileOccupancyEvaluator.ReinforcedWindowRadiationInsulation,
            };
            float At(Vector2Int tile) => walls.TryGetValue(tile, out float value) ? value : 1f;

            Assert.AreEqual(0.72f, RadiationPulse.LineInsulation(Vector2Int.zero, new Vector2Int(5, 0), At, 0f), 1e-5f);
            Assert.AreEqual(0.8f, RadiationPulse.LineInsulation(new Vector2Int(5, 0), new Vector2Int(4, 0), At, 0f), 1e-5f,
                "the target's tile counts");
        }

        [Test]
        public void HealthyCrystal_WallStopsIt_GlassDoesNot()
        {
            float threshold = SupermatterRadiation.Threshold(1500f, 0f);
            Assert.AreEqual(0.7f, threshold, 1e-5f, "/tg/: a standard N₂ engine pulses at 0.7");
            Assert.AreEqual(3f, SupermatterRadiation.ChancePercent(0f), 1e-4f);

            Assert.AreEqual(0f, RadiationPulse.PerceivedChance(3f, 8, 3f, TileOccupancyEvaluator.WallRadiationInsulation,
                threshold), "an ordinary wall stops it");
            Assert.Greater(RadiationPulse.PerceivedChance(3f, 8, 3f, TileOccupancyEvaluator.ReinforcedWindowRadiationInsulation,
                threshold), 0f, "reinforced glass doesn't");
        }

        [Test]
        public void PerceivedChance_IsThePulseChance_AtHalfRange_InTheOpen()
        {
            Assert.AreEqual(0.03f, RadiationPulse.PerceivedChance(3f, 8, 4f, 1f, 0.7f), 1e-4f);
            Assert.Greater(RadiationPulse.PerceivedChance(3f, 8, 1f, 1f, 0.7f), 0.03f, "closer is likelier");
        }

        [Test]
        public void FailingCrystal_ThresholdFalls_ChanceRises()
        {
            Assert.Less(SupermatterRadiation.Threshold(1500f, 50f), SupermatterRadiation.Threshold(1500f, 0f));
            Assert.Less(SupermatterRadiation.Threshold(0f, 50f), 1f, "a wrecked crystal radiates with no power");
            Assert.AreEqual(1f, SupermatterRadiation.Threshold(0f, 0f), 1e-5f, "a dormant healthy crystal doesn't");
            Assert.AreEqual(0f, SupermatterRadiation.Threshold(1500f, 100f), 1e-5f);
            Assert.AreEqual(40f, SupermatterRadiation.ChancePercent(100f), 1e-3f);
            Assert.AreEqual(21.5f, SupermatterRadiation.ChancePercent(50f), 1e-3f);
        }

        [Test]
        public void PerceivedDanger_FollowsTg()
        {
            Assert.AreEqual(RadiationDanger.Extreme, RadiationPulse.PerceivedDanger(40f, 0.9f, 0.7f));
            Assert.AreEqual(RadiationDanger.High, RadiationPulse.PerceivedDanger(3f, 0.9f, 0.7f));
            Assert.AreEqual(RadiationDanger.Low, RadiationPulse.PerceivedDanger(3f, 0.6f, 0.7f));
            Assert.AreEqual(RadiationDanger.Medium, RadiationPulse.PerceivedDanger(3f, 0.3f, 0.7f));
        }

        [Test]
        public void Geiger_ShowsTheLastPulse_ThenClearsAfterFiveSeconds()
        {
            var geiger = new GeigerCounterModel();
            Assert.AreEqual(RadiationDanger.None, geiger.Reading(0f));

            geiger.Sense(RadiationDanger.High, 10f);
            Assert.AreEqual(RadiationDanger.High, geiger.Reading(14.9f));
            geiger.Sense(RadiationDanger.Low, 12f);
            Assert.AreEqual(RadiationDanger.Low, geiger.Reading(16.9f), "the last pulse wins and restarts the clock");
            Assert.AreEqual(RadiationDanger.None, geiger.Reading(17f));
        }

        [Test]
        public void Geiger_PlaysOneSampleSetPerReading()
        {
            Assert.AreEqual(-1, GeigerCounterModel.FirstSample(RadiationDanger.None));
            Assert.AreEqual(0, GeigerCounterModel.FirstSample(RadiationDanger.Low));
            Assert.AreEqual(3 * GeigerCounterModel.SamplesPerLevel, GeigerCounterModel.FirstSample(RadiationDanger.Extreme));
        }

        /// <param name="slot">The type of container the suit is in: none for a bag's inside, null for lying about.</param>
        [TestCase(ContainerType.ExoSuit, RadiationDanger.High)]
        [TestCase(ContainerType.Hand, RadiationDanger.High)]
        [TestCase(ContainerType.None, RadiationDanger.None)]
        [TestCase(null, RadiationDanger.None)]
        public void SuitGeiger_ReadsOnlyWhileWornOrHeld(ContainerType? slot, RadiationDanger expected)
        {
            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                GameObject suit = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Content/WorldObjects/Items/Clothing/EngineerHardsuit.prefab"), scene);
                if (slot.HasValue)
                {
                    var holder = new GameObject();
                    SceneManager.MoveGameObjectToScene(holder, scene);
                    AttachedContainer container = holder.AddComponent<AttachedContainer>();
                    container.Init(new Vector2Int(10, 10), null);
                    typeof(AttachedContainer).GetField("_type", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .SetValue(container, slot.Value);
                    Assert.IsTrue(container.AddItem(suit.GetComponent<Item>()));
                }

                SuitGeiger geiger = suit.GetComponent<SuitGeiger>();
                geiger.ServerSense(RadiationDanger.High);

                Assert.AreEqual(expected, geiger.Reading);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static SystemicPools Tick(SystemicPools pools, ZoneDamageState[] zones, OrganState[] organs,
            ref RadiationState state, System.Random random)
        {
            float intake = RadiationSimulation.ToxinIntake(state, HealthSimulation.LiverClearance(organs, pools.BloodVolumeRatio));
            RadiationSimulation.Tick(ref state, HealthConstants.TickIntervalSeconds, random);
            return HealthSimulation.TickPools(pools, zones, organs, toxinIntake: intake);
        }

        private static OrganState[] HealthyOrgans() => new[]
        {
            OrganState.Default(OrganType.Heart),
            OrganState.Default(OrganType.LeftLung),
            OrganState.Default(OrganType.RightLung),
            OrganState.Default(OrganType.Liver),
            OrganState.Default(OrganType.Brain),
        };
    }
}
