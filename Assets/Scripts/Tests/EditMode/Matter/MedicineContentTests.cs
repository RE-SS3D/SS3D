using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Substances;
using SS3D.Systems.Substances.Editor;
using UnityEditor;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The chemist's reagents and recipes (chemistry.md §4) in the shipped registry: each medicine can be made from the
    /// dispenser's taps, at the heat it asks for, without a fire.
    /// </summary>
    public sealed class MedicineContentTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const float Room = 293.15f;

        private ReagentRegistry _registry;
        private ReactionResolver _resolver;
        private List<MixtureEntry> _beaker;
        private float _kelvin;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            _resolver = new ReactionResolver(_registry, _registry.Recipes);
            _beaker = new List<MixtureEntry>();
            _kelvin = Room;
        }

        [Test]
        public void EveryTap_IsAReagent_AndPoursAtRoomTemperature()
        {
            Assert.That(MedicineSeeds.Taps, Has.Length.EqualTo(25).And.Unique);
            foreach (string tap in MedicineSeeds.Taps)
            {
                Assert.That(_registry.TryGetIndex(tap, out ushort index), Is.True, tap);
                Assert.That(_registry.Get(index).FreezingPointKelvin, Is.LessThan(Room), tap);
            }
        }

        [Test]
        public void EveryMedicine_WorksWithoutALiver_AndNothingElseDoes()
        {
            for (ushort i = 0; i < _registry.Count; i++)
            {
                ReagentDefinition reagent = _registry.Get(i);
                if (reagent != null)
                {
                    Assert.That(reagent.ClearsWithoutLiver, Is.EqualTo(MedicineSeeds.DoseOf(reagent.Id) is { Medicine: true }), reagent.Id);
                }
            }
        }

        [Test]
        public void EveryRecipe_PouredAtItsParts_MakesAsMuchAsItUsed_AndLightsNothing()
        {
            foreach (MedicineSeeds.Recipe recipe in MedicineSeeds.Recipes)
            {
                _beaker.Clear();
                _kelvin = recipe.MinimumKelvin > 0f ? recipe.MinimumKelvin : Room;
                float poured = 0f;
                float lowestFlash = float.PositiveInfinity;
                foreach ((string id, float parts) in recipe.From)
                {
                    MixtureOperations.Add(_beaker, _registry.IndexOf(id), parts * 5f, float.PositiveInfinity);
                    poured += parts * 5f;
                }

                // The heater brings it up to its heat first: nothing in it may catch fire on the way.
                foreach (MixtureEntry entry in _beaker)
                {
                    ReagentDefinition part = _registry.Get(entry.Reagent);
                    Assert.That(part.BoilingPointKelvin > _kelvin || !part.IsLiquidAtRoomTemperature, Is.True,
                        $"{part.Id} boils away before {recipe.Id} reacts");
                    lowestFlash = System.Math.Min(lowestFlash, _registry.Get(entry.Reagent).FlashPointKelvin);
                }

                Assert.That(lowestFlash, Is.GreaterThan(_kelvin), $"{recipe.Id} catches fire before it reacts");
                Settle();
                foreach ((string id, float parts) in recipe.Makes)
                {
                    Assert.That(Volume(id), Is.EqualTo(parts * 5f).Within(0.01f), $"{recipe.Id} makes {id}");
                    Assert.That(_registry.Get(_registry.IndexOf(id)).BoilingPointKelvin,
                        Is.GreaterThan(id == "water" ? 0f : recipe.MinimumKelvin), $"{id} boils in its own beaker");
                }

                Assert.That(MixtureOperations.TotalVolumeMl(_beaker), Is.EqualTo(poured).Within(0.01f), recipe.Id);
            }
        }

        [Test]
        public void Libital_FromTapsAlone()
        {
            Pour(("welding_fuel", 5f), ("carbon", 5f), ("hydrogen", 5f), ("water", 15f), ("chlorine", 15f), ("oxygen", 45f), ("nitrogen", 45f));
            IsOnly("libital", 135f);
        }

        [Test]
        public void Aiuri_FromTapsAlone()
        {
            Pour(("hydrogen", 15f), ("nitrogen", 5f), ("sulfuric_acid", 20f), ("hydrogen", 40f));
            IsOnly("aiuri", 80f);
        }

        [Test]
        public void Antitoxin_FromTapsAndTheHeater()
        {
            Pour(("welding_fuel", 5f), ("carbon", 5f), ("hydrogen", 5f));
            Heat(460f);
            IsOnly("ash", 15f);
            Pour(("sodium", 7.5f), ("chlorine", 7.5f));
            IsOnly("antitoxin", 30f);
        }

        [Test]
        public void Antitoxin_WaitsForItsHeat()
        {
            Pour(("ash", 10f), ("salt", 10f));
            Assert.That(Volume("antitoxin"), Is.Zero);
            Heat(379f);
            Assert.That(Volume("antitoxin"), Is.Zero);
            Heat(380f);
            IsOnly("antitoxin", 20f);
        }

        [Test]
        public void Convermol_FromTapsAndTheHeater()
        {
            Pour(("welding_fuel", 5f), ("carbon", 5f), ("hydrogen", 5f), ("fluorine", 15f), ("hydrogen", 15f));
            Heat(370f);
            IsOnly("convermol", 45f);
        }

        [Test]
        public void Epinephrine_FromItsStepsAndTaps_InAnyOrder()
        {
            Pour(("phenol", 5f), ("acetone", 5f), ("diethylamine", 5f), ("oxygen", 5f), ("chlorine", 5f), ("hydrogen", 5f));
            IsOnly("epinephrine", 30f);
            _beaker.Clear();
            Pour(("hydrogen", 5f), ("chlorine", 5f), ("diethylamine", 5f), ("phenol", 5f), ("oxygen", 5f), ("acetone", 5f));
            IsOnly("epinephrine", 30f);
        }

        [Test]
        public void SalineGlucose_AndMannitol_FromTapsAlone()
        {
            Pour(("sodium", 5f), ("chlorine", 5f), ("water", 10f), ("sugar", 10f));
            IsOnly("saline_glucose", 30f);
            _beaker.Clear();
            Pour(("sugar", 15f), ("hydrogen", 15f), ("water", 15f));
            IsOnly("mannitol", 45f);
        }

        [Test]
        public void Morphine_FromTapsAndTheHeater_LeavesWater()
        {
            Pour(("carbon", 10f), ("hydrogen", 10f), ("ethanol", 5f), ("oxygen", 5f));
            Heat(480f);
            Assert.That(Volume("morphine"), Is.EqualTo(10f).Within(0.01f));
            Assert.That(Volume("water"), Is.EqualTo(20f).Within(0.01f));
        }

        private void Pour(params (string Id, float Ml)[] pours)
        {
            foreach ((string id, float ml) in pours)
            {
                MixtureOperations.Add(_beaker, _registry.IndexOf(id), ml, float.PositiveInfinity);
                Settle();
            }
        }

        private void Heat(float kelvin)
        {
            _kelvin = kelvin;
            Settle();
        }

        private void Settle()
        {
            for (int i = 0; i < SubstanceConstants.MaxChainedReactions; i++)
            {
                if (_resolver.Resolve(_beaker, _kelvin).Outcome != ReactionOutcome.Success)
                {
                    return;
                }
            }

            Assert.Fail("the mix never settles");
        }

        private float Volume(string id) => MixtureOperations.GetVolume(_beaker, _registry.IndexOf(id));

        private void IsOnly(string id, float ml)
        {
            Assert.That(Volume(id), Is.EqualTo(ml).Within(0.05f), id);
            Assert.That(MixtureOperations.TotalVolumeMl(_beaker), Is.EqualTo(ml).Within(0.05f), $"nothing but {id}");
        }
    }
}
