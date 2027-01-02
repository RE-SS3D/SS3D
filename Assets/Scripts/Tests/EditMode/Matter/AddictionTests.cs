using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Health;
using SS3D.Systems.Substances;
using UnityEditor;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Getting hooked, going without and getting over it (chemistry.md §8c), and what a stimulant does (smoking.md §2a), with the
    /// shipped reagents.
    /// </summary>
    public sealed class AddictionTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private ReagentRegistry _registry;
        private List<MixtureEntry> _blood;
        private BodyAddictions _body;
        private List<string> _lines;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            _blood = new List<MixtureEntry>();
            _body = new BodyAddictions();
            _lines = new List<string>();
        }

        [TestCase("nicotine", AddictionKind.Nicotine, 10f)]
        [TestCase("morphine", AddictionKind.Opioid, 30f)]
        [TestCase("whiskey", AddictionKind.Alcohol, 375f)]
        [TestCase("beer", AddictionKind.Alcohol, 625f)]
        public void SoMuchUsedUp_Hooks_AndALittleLessDoesNot(string id, AddictionKind kind, float hooksAfterMl)
        {
            Assert.That(_registry.Get(_registry.IndexOf(id)).HooksAfterMl, Is.EqualTo(hooksAfterMl));

            UseUp(id, hooksAfterMl * 0.95f);
            Assert.That(_body[kind].IsHooked, Is.False);

            UseUp(id, hooksAfterMl * 0.1f);
            Assert.That(_body[kind].IsHooked, Is.True);
            Assert.That(_body.Names(), Is.EqualTo(Addiction.NameOf(kind)));
            Assert.That(_body.Stage, Is.Zero, "not while it lasts");
        }

        [Test]
        public void Withdrawal_ComesAMinuteAfterTheLast_AndGetsWorseTwice()
        {
            Hook("nicotine");

            Run(58);
            Assert.That(_body.Stage, Is.Zero);
            Run(4);
            Assert.That((_body.Stage, _body.Shake), Is.EqualTo((1, 0.15f)));
            Assert.That(_body.CoughEverySeconds, Is.EqualTo(float.PositiveInfinity));
            Run(60);
            Assert.That((_body.Stage, _body.Shake, _body.CoughEverySeconds), Is.EqualTo((2, 0.35f, 50f)));
            Run(60);
            Assert.That((_body.Stage, _body.Shake, _body.CoughEverySeconds), Is.EqualTo((3, 0.6f, 20f)));
            Assert.That(_lines, Is.EqualTo(new[] { Addiction.CravesSmoke1, Addiction.CravesSmoke2, Addiction.CravesSmoke3 }));
        }

        [TestCase(1, 0.15f)]
        [TestCase(2, 0.35f)]
        [TestCase(3, 0.6f)]
        public void TheConsole_PutsABodyStraightIntoAStage_AndTakesItOutAgain(int stage, float shake)
        {
            _body.Set(AddictionKind.Nicotine, stage);
            Run(1);
            Assert.That((_body.Stage, _body.Shake, _lines.Count), Is.EqualTo((stage, shake, 1)));

            _body.Set(AddictionKind.Nicotine, 0);
            Run(1);
            Assert.That((_body.Stage, _body.Shake, _body[AddictionKind.Nicotine].IsHooked), Is.EqualTo((0, 0f, false)));
        }

        [Test]
        public void AnyOfIt_EndsTheWithdrawalAtOnce()
        {
            Hook("nicotine");
            Run(200);
            Assert.That(_body.Stage, Is.EqualTo(3));

            MixtureOperations.Add(_blood, _registry.IndexOf("nicotine"), 0.01f, 10000f);
            Run(1);

            Assert.That((_body.Stage, _body.Shake), Is.EqualTo((0, 0f)));
            Assert.That(_body[AddictionKind.Nicotine].IsHooked, Is.True);
        }

        [Test]
        public void WithAStoppedLiver_NothingIsMissing_WhileItIsStillInTheBlood()
        {
            Hook("nicotine");
            MixtureOperations.Add(_blood, _registry.IndexOf("nicotine"), 5f, 10000f);
            float points = _body[AddictionKind.Nicotine].Points;

            Run(300, liver: 0f);

            Assert.That((_body.Stage, _body[AddictionKind.Nicotine].Points), Is.EqualTo((0, points)), "none is used up either");
        }

        [Test]
        public void TwoDrugsAtOnce_AreEachSaid()
        {
            _body.Set(AddictionKind.Nicotine, 1);
            _body.Set(AddictionKind.Alcohol, 2);

            Run(1);

            Assert.That(_lines, Is.EqualTo(new[] { Addiction.CravesSmoke1, Addiction.CravesDrink2 }));
            Assert.That(_body.Names(), Is.EqualTo("nicotine, alcohol"));
        }

        [TestCase(1, 1, 0, 0.3f)]
        [TestCase(2, 1, 0, 0.5f)]
        [TestCase(3, 0, 3, 0.75f)]
        [TestCase(3, 3, 0, 1f)]
        [TestCase(3, 3, 3, 1f)]
        public void SeveralWithdrawals_ShakeTogether_UpToTheHardest(int nicotine, int alcohol, int opioid, float shake)
        {
            _body.Set(AddictionKind.Nicotine, nicotine);
            _body.Set(AddictionKind.Alcohol, alcohol);
            _body.Set(AddictionKind.Opioid, opioid);

            Run(1);

            Assert.That(_body.Shake, Is.EqualTo(shake).Within(1e-4f));
            Assert.That(_body.Stage, Is.EqualTo(System.Math.Max(nicotine, System.Math.Max(alcohol, opioid))), "the stages don't add up");
        }

        [Test]
        public void EveryKindOfDrug_HasOneProfile()
        {
            var kinds = new List<AddictionKind>();
            foreach (AddictionProfile profile in Addiction.Profiles)
            {
                kinds.Add(profile.Kind);
                Assert.That(profile.Name, Is.Not.Empty);
                for (int stage = 0; stage <= Addiction.WorstStage; stage++)
                {
                    Assert.That(profile.LineAt(stage), Is.Not.Empty, $"{profile.Kind} {stage}");
                }

                Assert.That((profile.ShakeAt(0), profile.CoughEverySeconds(0)), Is.EqualTo((0f, float.PositiveInfinity)));
            }

            var all = new List<AddictionKind>((AddictionKind[])System.Enum.GetValues(typeof(AddictionKind)));
            all.Remove(AddictionKind.None);
            Assert.That(kinds, Is.EquivalentTo(all));
        }

        [TestCase(600f, 200, 300)]
        [TestCase(1000f, 420, 560)]
        public void ItWearsOff_LaterTheMoreWasUsed(float points, int fromSeconds, int toSeconds)
        {
            var state = new AddictionState { Points = points, IsHooked = true };
            int seconds = 0;
            while (state.IsHooked && seconds < 2000)
            {
                state = Addiction.Step(state, isInBlood: false, gained: 0f, seconds: 1f);
                seconds++;
            }

            Assert.That(seconds, Is.InRange(fromSeconds, toSeconds));
        }

        [Test]
        public void GettingOverIt_IsSaid_Once()
        {
            Hook("morphine");
            Run(600);

            Assert.That(_body[AddictionKind.Opioid].IsHooked, Is.False);
            Assert.That(_body.Names(), Is.Empty);
            Assert.That(_lines, Is.EqualTo(new[] { Addiction.CravesOpioid1, Addiction.CravesOpioid2, Addiction.CravesOpioid3, Addiction.OverOpioid }));
        }

        [Test]
        public void OnlyDrugs_Hook([Values("lsd", "libital", "water", "omnizine")] string id) =>
            Assert.That(_registry.Get(_registry.IndexOf(id)).Addiction, Is.EqualTo(AddictionKind.None));

        [Test]
        public void Nicotine_StimulatesWhileItLasts()
        {
            Assert.That(BodyChemistry.Holds(_blood, _registry).Stimulant, Is.False);
            MixtureOperations.Add(_blood, _registry.IndexOf("nicotine"), 7f, 10000f);
            Assert.That(BodyChemistry.Holds(_blood, _registry).Stimulant, Is.True);

            BodyChemistry.Metabolise(_blood, _registry, 1f, 130f, SystemicPools.Default);
            Assert.That(BodyChemistry.Holds(_blood, _registry).Stimulant, Is.True, "a cigarette is felt for over two minutes");
        }

        // Half a cigarette's 15 mL reaches the blood, over about 15 s with a breath between pulls.
        [TestCase(2, false)]
        [TestCase(3, true)]
        public void ThreeCigarettesInARow_Poison_TwoDoNot(int cigarettes, bool isPoisoned)
        {
            SystemicPools pools = SystemicPools.Default;
            for (int second = 0; second < cigarettes * 15; second++)
            {
                MixtureOperations.Add(_blood, _registry.IndexOf("nicotine"), 0.5f, 10000f);
                pools = BodyChemistry.Metabolise(_blood, _registry, 1f, 1f, pools);
            }

            Assert.That(pools.ToxinConcentration > 0f, Is.EqualTo(isPoisoned));
        }

        [Test]
        public void AStimulant_StillsAShakingBody()
        {
            var modifiers = new List<IHealthEffectModifier> { new Nerved { Shake = 0.37f, Withdrawal = 2 } };
            HealthSnapshot shaking = Nerves.Apply(HealthSnapshot.Default, modifiers);
            Assert.That((shaking.Shake, shaking.Withdrawal, shaking.Stimulated), Is.EqualTo((0.35f, 2, false)));
            Assert.That(Nerves.ShakeOf(shaking), Is.EqualTo(0.35f));

            modifiers.Add(new Nerved { Stimulates = true });
            Assert.That(Nerves.ShakeOf(Nerves.Apply(HealthSnapshot.Default, modifiers)), Is.Zero);

            HealthSnapshot dead = HealthSnapshot.Default;
            dead.State = HealthState.Dead;
            Assert.That(Nerves.Apply(dead, modifiers).Shake, Is.Zero);
        }

        [Test]
        public void Stamina_ComesBackATenthSlowerAStage([Range(0, 3)] int stage) =>
            Assert.That(Addiction.StaminaRecovery(stage), Is.EqualTo(1f - (0.1f * stage)).Within(1e-5f));

        private void Hook(string id)
        {
            ReagentDefinition reagent = _registry.Get(_registry.IndexOf(id));
            UseUp(id, reagent.HooksAfterMl * 1.02f);
            Assert.That(_body[reagent.Addiction].IsHooked, Is.True);
        }

        private void UseUp(string id, float volumeMl)
        {
            MixtureOperations.Add(_blood, _registry.IndexOf(id), volumeMl, 10000f);
            for (int i = 0; i < 20000 && _blood.Count > 0; i++)
            {
                Run(1);
            }

            Assert.That(_blood, Is.Empty);
        }

        // As BodyReagents does it: what is about to be cleared counts, then it is.
        private void Run(int seconds, float liver = 1f)
        {
            for (int i = 0; i < seconds; i++)
            {
                _body.Tick(_blood, _registry, liver, 1f);
                _lines.AddRange(_body.Lines);
                BodyChemistry.Metabolise(_blood, _registry, liver, 1f, SystemicPools.Default);
            }
        }

        private sealed class Nerved : IHealthEffectModifier
        {
            public bool Stimulates { get; set; }

            public float Shake { get; set; }

            public int Withdrawal { get; set; }

            public void ApplyTick(ref SystemicPools pools, OrganState[] organs)
            {
            }
        }
    }
}
