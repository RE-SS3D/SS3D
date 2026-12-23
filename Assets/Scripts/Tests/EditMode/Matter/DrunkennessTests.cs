using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Health;
using SS3D.Systems.Substances;
using UnityEditor;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Getting drunk (chemistry.md §8a) on the shipped registry: where a glass takes a body, that water and time bring it down,
    /// and what each level does.
    /// </summary>
    public sealed class DrunkennessTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const float Glass = 250f;

        private ReagentRegistry _registry;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
        }

        [TestCase("space_cola", 0f, 0f)]
        [TestCase("beer", Drunkenness.FlushedFrom, Drunkenness.SwaysFrom)]
        [TestCase("wine", Drunkenness.FlushedFrom, Drunkenness.VeryFlushedFrom)]
        [TestCase("whiskey", Drunkenness.VeryFlushedFrom, Drunkenness.BlurryFrom)]
        public void AGlass_TakesABodyThisFar(string drink, float atLeast, float atMost)
        {
            float peak = Peak(900, (drink, Glass));
            Assert.That(peak, Is.InRange(atLeast, atMost));
        }

        [Test]
        public void TwoGlassesOfSpirits_KnockABodyOut_AndItComesTo()
        {
            var body = new Body(_registry);
            bool wentOut = false;
            int second = 0;
            for (; second < 3600 && !(wentOut && !body.PassedOut); second++)
            {
                if (second is 0 or 60)
                {
                    body.Drink("whiskey", 150f);
                    body.Drink("vodka", 100f);
                }

                body.Tick();
                wentOut |= body.PassedOut;
            }

            Assert.That(wentOut, Is.True, "drank enough to pass out");
            Assert.That(body.PassedOut, Is.False, $"never came to in {second} s, level {body.Level}");
        }

        [Test]
        public void ABottleOfWhiskey_KnocksABodyOutOnItsOwn()
        {
            Assert.That(Peak(600, ("whiskey", 900f)), Is.GreaterThan(Drunkenness.PassesOutAt));
        }

        [Test]
        public void TheScanner_CountsDrinksTogetherAsAlcohol()
        {
            var snapshot = new SS3D.UI.MachineInterface.HealthScanSnapshot();
            var blood = new List<MixtureEntry> { new(_registry.IndexOf("vodka"), 60f), new(_registry.IndexOf("space_cola"), 80f), new(_registry.IndexOf("beer"), 40f) };
            SS3D.UI.MachineInterface.HealthScanSnapshotBuilder.SetBloodstream(ref snapshot, blood, _registry);

            Assert.That(snapshot.BloodReagentNames, Is.EqualTo(new[] { "Alcohol", "Space Cola" }));
            Assert.That(snapshot.BloodReagentMl, Is.EqualTo(new[] { 100f, 80f }));
        }

        [Test]
        public void Water_DilutesADrink_AndSobers()
        {
            Assert.That(Peak(600, ("whiskey", 100f), ("water", 200f)), Is.LessThan(Peak(600, ("whiskey", 100f)) * 0.6f));
        }

        [Test]
        public void ADrunk_CanStillTakeAnInjection()
        {
            var stomach = new List<MixtureEntry> { new(_registry.IndexOf("whiskey"), 900f) };
            var blood = new List<MixtureEntry>();
            for (int second = 0; second < 120; second++)
            {
                BodyChemistry.Absorb(stomach, blood, 1f);
            }

            Assert.That(BodyChemistry.BloodReagentCapacityMl - MixtureOperations.TotalVolumeMl(blood),
                Is.EqualTo(BodyChemistry.BloodKeptForInjectionsMl).Within(0.01f));
        }

        [Test]
        public void ItWearsOff()
        {
            var nothing = new List<MixtureEntry>();
            float level = 60f;
            for (int second = 0; second < 600; second++)
            {
                level = Drunkenness.Step(level, nothing, _registry, _registry.IndexOf("water"), 1f);
            }

            Assert.That(level, Is.Zero);
        }

        [Test]
        public void TheDrift_IsNoneSober_AndWandersToBothSidesDrunk()
        {
            float least = 0f;
            float most = 0f;
            for (float time = 0f; time < 120f; time += 0.1f)
            {
                Assert.That(Drunkenness.DriftDegrees(Drunkenness.SwaysFrom, time), Is.Zero);
                float drift = Drunkenness.DriftDegrees(80f, time);
                least = System.Math.Min(least, drift);
                most = System.Math.Max(most, drift);
                Assert.That(Drunkenness.DriftDegrees(80f, time + 0.02f), Is.EqualTo(drift).Within(4f), "it turns smoothly");
            }

            Assert.That(least, Is.LessThan(-10f));
            Assert.That(most, Is.GreaterThan(10f));
        }

        [Test]
        public void APassedOutBody_IsUnconscious_WithNothingElseChanged()
        {
            HealthSnapshot snapshot = Drunkenness.Apply(HealthSnapshot.Default, new List<IHealthEffectModifier> { new Out() });

            Assert.That(snapshot.IsConscious, Is.False);
            Assert.That(snapshot.CanUseArms, Is.False);
            Assert.That(snapshot.MovementSpeedMultiplier, Is.Zero);
            Assert.That(snapshot.State, Is.EqualTo(HealthState.Healthy));
            Assert.That(snapshot.Drunk, Is.EqualTo(95f), "whole levels");
            Assert.That(BodyPresentationIntent.FromSnapshot(snapshot), Is.EqualTo(Systems.Entities.Humanoid.BodyPresentationState.Collapsed));
        }

        [Test]
        public void Slurring_GrowsWithTheLevel_AndStaysWithinTheLimit()
        {
            const string line = "Bartender, one more glass of space cola, please.";
            Assert.That(SpeechSlur.Apply(line, 20f, 200, () => 0.99f), Is.EqualTo(line), "no roll lands");
            Assert.That(SpeechSlur.Apply("so", 100f, 200, () => 0f), Is.EqualTo("chu"));
            Assert.That(SpeechSlur.Apply("So", 100f, 200, () => 0f), Is.EqualTo("Chu"));
            Assert.That(SpeechSlur.Apply(line, 100f, 40, () => 0f).Length, Is.EqualTo(40));
        }

        private float Peak(int seconds, params (string Drink, float Ml)[] drinks)
        {
            var body = new Body(_registry);
            foreach ((string drink, float ml) in drinks)
            {
                body.Drink(drink, ml);
            }

            float peak = 0f;
            for (int second = 0; second < seconds; second++)
            {
                body.Tick();
                peak = System.Math.Max(peak, body.Level);
            }

            TestContext.WriteLine($"{string.Join(" + ", System.Array.ConvertAll(drinks, d => $"{d.Ml} mL {d.Drink}"))}: peak {peak:0.0}");
            return peak;
        }

        // A stomach and a blood, stepped as BodyReagents steps them.
        private sealed class Body
        {
            private readonly ReagentRegistry _registry;
            private readonly List<MixtureEntry> _stomach = new();
            private readonly List<MixtureEntry> _blood = new();

            public Body(ReagentRegistry registry) => _registry = registry;

            public float Level { get; private set; }

            public bool PassedOut { get; private set; }

            public void Drink(string reagent, float ml) =>
                MixtureOperations.Add(_stomach, _registry.IndexOf(reagent), ml, BodyChemistry.StomachCapacityMl);

            public void Tick()
            {
                BodyChemistry.Absorb(_stomach, _blood, 1f);
                Level = Drunkenness.Step(Level, _blood, _registry, _registry.IndexOf("water"), 1f);
                PassedOut = Drunkenness.PassedOut(Level, PassedOut);
                BodyChemistry.Metabolise(_blood, _registry, 1f, 1f, SystemicPools.Default);
            }
        }

        private sealed class Out : IHealthEffectModifier
        {
            public float Drunk => 95.2f;

            public bool PassedOut => true;

            public void ApplyTick(ref SystemicPools pools, OrganState[] organs)
            {
            }
        }
    }
}
