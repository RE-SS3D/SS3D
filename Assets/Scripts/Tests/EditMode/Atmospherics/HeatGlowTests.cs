using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using UnityEditor;
using UnityEngine;

namespace EditorTests.Atmospherics
{
    /// <summary>How hot gas makes a heat-exchange pipe glow (atmospherics.md §6).</summary>
    public sealed class HeatGlowTests
    {
        [TestCase(AtmosConstants.StandardTemperature, 0)]
        [TestCase(HeatGlow.StartKelvin, 0)]
        [TestCase(1250f, HeatGlow.MaxLevel / 2)]
        [TestCase(HeatGlow.FullKelvin, HeatGlow.MaxLevel)]
        [TestCase(20000f, HeatGlow.MaxLevel)]
        public void Glow_RunsFrom500To2000Kelvin(float kelvin, int level) =>
            Assert.AreEqual(level, HeatGlow.LevelOf(kelvin));

        [Test]
        public void AHeaterAtItsHighest_JustGlows() =>
            Assert.That(HeatGlow.LevelOf(AtmosThermomachine.MaxTargetTemperature), Is.InRange(1, 4));

        [Test]
        public void ASteadyLine_KeepsItsGlow_AndAChangedOneMoves()
        {
            const float Step = (HeatGlow.FullKelvin - HeatGlow.StartKelvin) / HeatGlow.MaxLevel;
            float tenth = HeatGlow.StartKelvin + (10f * Step);
            Assert.AreEqual(10, HeatGlow.LevelAfter(10, tenth + (0.6f * Step)));
            Assert.AreEqual(10, HeatGlow.LevelAfter(10, tenth - (0.6f * Step)));
            Assert.AreEqual(11, HeatGlow.LevelAfter(10, tenth + (0.9f * Step)));
            Assert.AreEqual(0, HeatGlow.LevelAfter(1, AtmosConstants.StandardTemperature), "a cold line goes dark");
        }

        [Test]
        public void Emission_BrightensFromRedToOrange()
        {
            Assert.AreEqual(Color.black, HeatGlow.EmissionOf(0));
            Color previous = HeatGlow.EmissionOf(1);
            Assert.That(previous.r, Is.GreaterThan(0f));
            Assert.That(previous.g, Is.LessThan(0.01f), "dull red at first");
            for (byte level = 2; level <= HeatGlow.MaxLevel; level++)
            {
                Color now = HeatGlow.EmissionOf(level);
                Assert.That(now.r, Is.GreaterThan(previous.r));
                Assert.That(now.g, Is.GreaterThanOrEqualTo(previous.g).And.LessThan(now.r));
                previous = now;
            }
        }

        [Test]
        public void Materials_AreSharedPerLevel_AndLeaveTheColdOneAlone()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/AtmosPipesHeatExchange.prefab");
            Material cold = prefab.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.AreSame(cold, HeatGlow.MaterialFor(cold, 0));

            Material hot = HeatGlow.MaterialFor(cold, 20);
            Assert.AreNotSame(cold, hot);
            Assert.AreSame(hot, HeatGlow.MaterialFor(cold, 20));
            Assert.AreEqual(HeatGlow.EmissionOf(20), hot.GetColor("_EmissionColor"), "the pipe's own shader takes the glow");
            Assert.AreEqual(0f, cold.GetColor("_EmissionColor").maxColorComponent);
            Assert.IsTrue(HeatGlow.IsOf(cold, hot));
            Assert.IsTrue(HeatGlow.IsOf(cold, cold));
        }

        [Test]
        public void AnEmptyLine_NeverGlows()
        {
            var line = new GasPipeNetworkRecord(new GasPipeNetworkId(1), AtmosConstants.DefaultGasCount) { Temperature = 1500f };
            var publisher = new HeatGlowPublisher(null, null, AtmosConstants.DefaultGasCount);
            Assert.AreEqual(0, publisher.GlowOf(line));

            line.Moles[AtmosConstants.Nitrogen.Value] = 1f;
            Assert.AreEqual(HeatGlow.LevelOf(1500f), publisher.GlowOf(line));
        }
    }
}
