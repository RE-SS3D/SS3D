using NUnit.Framework;
using SS3D.Systems.Electricity;
using UnityEditor;
using UnityEngine;

namespace EditorTests.ElectricityTests
{
    /// <summary>What a fuel generator burns, how hot it runs and what it starts with (electricity.md §2).</summary>
    public class GeneratorRulesTests
    {
        private const string PacManPath = "Assets/Content/WorldObjects/Furniture/Machines/Engineering/PacManGenerator.prefab";

        [Test]
        public void Fuel_LastsSixMinutesASheet_AndTwiceThePowerBurnsTwiceTheFuel()
        {
            Assert.AreEqual(1f, GeneratorRules.SheetsBurnt(1, 360f), 0.001f);
            Assert.AreEqual(4f, GeneratorRules.SheetsBurnt(4, 360f), 0.001f);
            Assert.AreEqual(15 * 360f, GeneratorRules.SecondsLeft(15, 0f, 1), 0.01f, "a mapped generator runs 90 minutes");
            Assert.AreEqual(900f, GeneratorRules.SecondsLeft(9, 1f, 4), 0.01f, "the sheet it is burning counts");
        }

        [Test]
        public void Bay_TakesOnlyWhatFits()
        {
            Assert.AreEqual(10, GeneratorRules.SheetsTaken(15, 10));
            Assert.AreEqual(5, GeneratorRules.SheetsTaken(45, 10));
            Assert.AreEqual(0, GeneratorRules.SheetsTaken(50, 10));
        }

        [TestCase(0, 0f, GeneratorFuelState.Empty)]
        [TestCase(0, 0.4f, GeneratorFuelState.Low)]
        [TestCase(4, 0f, GeneratorFuelState.Low)]
        [TestCase(5, 0f, GeneratorFuelState.Fine)]
        public void FuelState_CountsTheSheetBeingBurnt(int sheets, float burning, GeneratorFuelState expected) =>
            Assert.AreEqual(expected, GeneratorRules.FuelState(sheets, burning));

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void SafeLevels_NeverBlowUp_EvenWithTheWorstRolls(int level)
        {
            int heat = 0;
            for (int i = 0; i < 2000; i++)
            {
                heat = GeneratorRules.NextHeat(heat, true, level, 1f);
                Assert.IsFalse(GeneratorRules.BlowsUp(heat));
            }

            Assert.AreEqual(76 + level * 10, heat);
        }

        [Test]
        public void Overdrive_BlowsUp_ButNotAtOnce()
        {
            Random.State before = Random.state;
            Random.InitState(1);
            try
            {
                int heat = 0;
                int steps = 0;
                while (!GeneratorRules.BlowsUp(heat) && steps < 5000)
                {
                    heat = GeneratorRules.NextHeat(heat, true, GeneratorRules.OverdriveLevel, Random.value);
                    steps++;
                }

                Assert.That(steps * GeneratorRules.HeatStepSeconds, Is.InRange(120f, 900f), "seconds until it blows");
            }
            finally
            {
                Random.state = before;
            }
        }

        [Test]
        public void Heat_FallsWhenOff_AndWhenTurnedDown()
        {
            Assert.AreEqual(98, GeneratorRules.NextHeat(100, false, 4, 0f));
            Assert.AreEqual(0, GeneratorRules.NextHeat(1, false, 4, 0f));
            Assert.AreEqual(270, GeneratorRules.NextHeat(280, true, 1, 1f));
            Assert.AreEqual(86, GeneratorRules.NextHeat(90, true, 1, 1f), "down to the level's ceiling");
        }

        [TestCase(199, false)]
        [TestCase(200, true)]
        public void Overheating_StartsAt200Heat(int heat, bool expected) =>
            Assert.AreEqual(expected, GeneratorRules.Overheating(heat));

        [Test]
        public void Level_IsClampedByTheLimiter()
        {
            Assert.AreEqual(4, GeneratorRules.ClampLevel(5, false));
            Assert.AreEqual(5, GeneratorRules.ClampLevel(9, true));
            Assert.AreEqual(1, GeneratorRules.ClampLevel(0, true));
        }

        [Test]
        public void Prefab_StartsFuelled_AndSavesOnlyWhatDiffers()
        {
            GameObject go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PacManPath));
            try
            {
                FuelPowerGenerator generator = go.GetComponent<FuelPowerGenerator>();
                Assert.AreEqual(GeneratorRules.MappedSheets, generator.Sheets);
                Assert.AreEqual(10f, generator.RatedPowerKw);
                Assert.IsNull(generator.CaptureSetup(), "the defaults aren't saved");

                generator.RestoreSetup("{\"on\":false,\"powerLevel\":3,\"sheets\":40}");
                Assert.AreEqual(40, generator.Sheets);
                Assert.AreEqual(30f, generator.RatedPowerKw);
                StringAssert.Contains("\"sheets\":40", generator.CaptureSetup());

                generator.RestoreSetup("{\"on\":false}");
                Assert.AreEqual(GeneratorRules.MappedSheets, generator.Sheets, "a map from before fuel gets the default");

                generator.RestoreSetup("{\"on\":false,\"powerLevel\":1,\"sheets\":0}");
                Assert.IsFalse(generator.MayTurnOn, "empty, it can't start");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
