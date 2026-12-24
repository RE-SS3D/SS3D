using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Hallucinations;
using SS3D.Systems.Health;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Substances;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>LSD (chemistry.md §8b): how a dose comes on and ends, that it harms nothing, and what isn't there.</summary>
    public sealed class TrippingTests
    {
        private ReagentRegistry _registry;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>("Assets/Content/Systems/Substances/CoreReagentRegistry.asset");
            _registry.Initialize();
        }

        [Test]
        public void ASwallowedPill_CreepsUp_LastsMinutes_AndHarmsNothing()
        {
            (List<float> levels, SystemicPools pools) = Swallow(10f, 600);

            Assert.That(levels[4], Is.LessThan(Tripping.HallucinatesFrom), "it creeps up");
            Assert.That(levels.Max(), Is.InRange(0.6f, 1f));
            Assert.That(levels.Count(level => level >= Tripping.HallucinatesFrom), Is.InRange(90, 240), "seconds of hallucinating");
            Assert.That(levels[^1], Is.LessThan(0.02f), "and it ends");
            Assert.That(pools.ToxinConcentration, Is.Zero);
        }

        [Test]
        public void MoreOfIt_LastsLonger_ButGetsNoStrongerThanFull_AndPoisonsNobody()
        {
            (List<float> levels, SystemicPools pools) = Swallow(50f, 900);

            Assert.That(levels.Max(), Is.LessThanOrEqualTo(1f));
            Assert.That(levels.Count(level => level >= Tripping.HallucinatesFrom), Is.GreaterThan(240));
            Assert.That(pools.ToxinConcentration, Is.Zero);
        }

        [Test]
        public void OnlyLsd_MakesABodyTrip()
        {
            Assert.That(_registry.Definitions.Where(reagent => reagent.TripMl > 0f).Select(reagent => reagent.Id), Is.EqualTo(new[] { "lsd" }));
        }

        [Test]
        public void TheRecipeBook_ListsIt_WithTheStepsToGetThere()
        {
            DispenserRecipeRow row = DispenserRecipeBook.Of(_registry).Medicines.Single(recipe => recipe.Name == "LSD");

            Assert.That(row.Parts, Is.EqualTo("1 silicon · 1 hydrogen · 1 antitoxin"));
            Assert.That(row.Does, Is.Not.Empty);
            Assert.That(row.Heat, Is.Empty);
        }

        [Test]
        public void TheSnapshot_CarriesItInCoarseSteps_AndTheViewFollowsUnlessOut()
        {
            HealthSnapshot tripping = Tripping.Apply(HealthSnapshot.Default, new List<IHealthEffectModifier> { new Trips() });

            Assert.That(tripping.Trip, Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(HealthScreenEffectMapper.Compute(tripping).Trip, Is.EqualTo(tripping.Trip));
            Assert.IsTrue(HallucinationRules.Hallucinates(tripping));

            tripping.IsConscious = false;
            Assert.That(HealthScreenEffectMapper.Compute(tripping).Trip, Is.Zero);
            Assert.IsFalse(HallucinationRules.Hallucinates(tripping));
            Assert.IsFalse(HallucinationRules.Hallucinates(HealthSnapshot.Default));
        }

        [Test]
        public void AStrongTrip_BringsThemTwiceAsOften()
        {
            Assert.That(HallucinationRules.Wait(0f, 0f), Is.EqualTo(20f));
            Assert.That(HallucinationRules.Wait(0f, 1f), Is.EqualTo(80f));
            Assert.That(HallucinationRules.Wait(1f, 1f), Is.EqualTo(40f));
        }

        [Test]
        public void EveryFalseSoundAndLine_Exists()
        {
            foreach (FalseSound sound in HallucinationRules.Sounds)
            {
                string path = AssetDatabase.GUIDToAssetPath(sound.Clip);
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<AudioClip>(path), sound.Clip);
                Assert.That(sound.Metres, Is.LessThan(HallucinationRules.HeardWithin), path);
            }

            foreach (string line in HallucinationRules.Lines.Append(Tripping.ComesOnLine))
            {
                Assert.IsNotNull(ActionMessageKeys.EnglishFor(line), line);
            }
        }

        [Test]
        public void TheHue_IsLeftToTheGrade_WhenNobodyTrips()
        {
            var adjustments = ScriptableObject.CreateInstance<ColorAdjustments>();
            ScreenEffectsSubSystem.ApplyColorAdjustments(adjustments, 0f, 0f, 0f, 90f);
            Assert.IsTrue(adjustments.active && adjustments.hueShift.overrideState);
            Assert.IsFalse(adjustments.saturation.overrideState);

            ScreenEffectsSubSystem.ApplyColorAdjustments(adjustments, 0f, 0f, 0f);
            Assert.IsFalse(adjustments.active || adjustments.hueShift.overrideState);
            Object.DestroyImmediate(adjustments);
        }

        private (List<float> Levels, SystemicPools Pools) Swallow(float ml, int seconds)
        {
            var stomach = new List<MixtureEntry>();
            var blood = new List<MixtureEntry>();
            MixtureOperations.Add(stomach, _registry.IndexOf("lsd"), ml, float.PositiveInfinity);
            SystemicPools pools = SystemicPools.Default;
            var levels = new List<float>();
            float level = 0f;
            for (int i = 0; i < seconds; i++)
            {
                BodyChemistry.Absorb(stomach, blood, 1f);
                level = Tripping.Step(level, Tripping.Target(blood, _registry), 1f);
                pools = BodyChemistry.Metabolise(blood, _registry, 1f, 1f, pools);
                levels.Add(level);
            }

            return (levels, pools);
        }

        private sealed class Trips : IHealthEffectModifier
        {
            public float Trip => 0.76f;

            public void ApplyTick(ref SystemicPools pools, OrganState[] organs)
            {
            }
        }
    }
}
