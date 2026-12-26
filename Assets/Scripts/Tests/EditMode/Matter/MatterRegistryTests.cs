using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Networking;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile.GasMarkers;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The matter model's phase 1 (2026-12_matter-model.md): one reagent registry for every substance, gases included, read
    /// by <c>ushort</c> index at runtime and by string id in saves, and hashed for the connect handshake.
    /// </summary>
    public sealed class MatterRegistryTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private ReagentRegistry _registry;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            Assert.That(_registry, Is.Not.Null);
        }

        [Test]
        public void TheCoreGases_AreReagents_InTheSlotsAtmosReads()
        {
            Assert.That(AtmosGasTable.CoreSlotsMatch(_registry, out string problem), Is.True, problem);
            Assert.That(_registry.Gases, Has.Count.EqualTo(GasDefaults.CoreGasCount));
            Assert.That(_registry.GasIndexOf("oxygen"), Is.EqualTo(AtmosConstants.Oxygen.Value));
            Assert.That(_registry.GasIndexOf("nitrogen"), Is.EqualTo(AtmosConstants.Nitrogen.Value));
            Assert.That(_registry.GasIndexOf("carbon_dioxide"), Is.EqualTo(AtmosConstants.CarbonDioxide.Value));
            Assert.That(_registry.GasIndexOf("plasma"), Is.EqualTo(AtmosConstants.Plasma.Value));
            Assert.That(_registry.GasIndexOf("water"), Is.EqualTo(AtmosConstants.WaterVapour.Value), "water vapour (Decision 74)");
            Assert.That(_registry.GasIndexOf("tobacco_smoke"), Is.EqualTo(AtmosConstants.TobaccoSmoke.Value), "what cigarettes give off (smoking.md §6a)");
            Assert.That(_registry.GetGas(AtmosConstants.WaterVapour.Value).GasForm.Condenses, Is.True);
            Assert.That(_registry.GetGas(AtmosConstants.Plasma.Value).GasForm.Condenses, Is.False, "plasma never condenses");
        }

        [Test]
        public void EveryGasReagent_KeepsTheOldGasTableExactly()
        {
            foreach (GasDefault gas in GasDefaults.Core)
            {
                ReagentDefinition reagent = _registry.GetGas(gas.Id);
                Assert.That(reagent.MolarMass, Is.EqualTo(gas.MolarMass), gas.DisplayName);
                Assert.That(reagent.GasHeatCapacity, Is.EqualTo(gas.SpecificHeat), gas.DisplayName);
                Assert.That(reagent.Symbol, Is.EqualTo(gas.Symbol), gas.DisplayName);
                Assert.That(reagent.GasForm.PanelColor, Is.EqualTo(gas.PanelColor), gas.DisplayName);
                Assert.That(reagent.GasForm.IsToxic, Is.EqualTo(gas.Toxic), gas.DisplayName);
            }

            float[] heats = AtmosGasTable.SpecificHeats(_registry);
            float[] masses = AtmosGasTable.MolarMasses(_registry);
            Assert.That(heats, Has.Length.EqualTo(AtmosConstants.MaxGasTypes));
            for (int slot = 0; slot < GasDefaults.CoreGasCount; slot++)
            {
                Assert.That(heats[slot], Is.EqualTo(GasDefaults.Core[slot].SpecificHeat));
                Assert.That(masses[slot], Is.EqualTo(GasDefaults.Core[slot].MolarMass));
            }

            Assert.That(AtmosGasTable.ToxicGases(_registry), Is.EqualTo(1UL << AtmosConstants.Plasma.Value));
            Assert.That(AtmosGasTable.SlotCount(_registry), Is.EqualTo(GasDefaults.CoreGasCount));
        }

        [Test]
        public void TheGasLooks_AreTheOnesTheOldGasAssetsCarried()
        {
            GasVisualProfile oxygen = _registry.GetGas(AtmosConstants.Oxygen.Value).GasForm.VisualProfile;
            GasVisualProfile nitrogen = _registry.GetGas(AtmosConstants.Nitrogen.Value).GasForm.VisualProfile;
            GasVisualProfile carbonDioxide = _registry.GetGas(AtmosConstants.CarbonDioxide.Value).GasForm.VisualProfile;
            GasVisualProfile plasma = _registry.GetGas(AtmosConstants.Plasma.Value).GasForm.VisualProfile;

            Assert.That(oxygen.ScatterStrength, Is.Zero, "oxygen shows no haze");
            Assert.That(nitrogen.ScatterStrength, Is.Zero, "nitrogen shows no haze");
            Assert.That(carbonDioxide.ScatterStrength, Is.EqualTo(4f));
            Assert.That(carbonDioxide.ScatterColor, Is.EqualTo(new Color(0.18f, 0.16f, 0.14f, 1f)));
            Assert.That(plasma.ScatterStrength, Is.EqualTo(1.2f));
            Assert.That(plasma.EmissionColor, Is.EqualTo(new Color(0.75f, 0.2f, 1f, 1f)));
            Assert.That(plasma.EmissionIntensity, Is.EqualTo(1f));
            Assert.That(plasma.GroundPool, Is.EqualTo(1f));
        }

        [Test]
        public void EveryReagent_HasHeatForEachPhase()
        {
            foreach (ReagentDefinition reagent in _registry.Definitions)
            {
                Assert.That(reagent.SolidHeatCapacity, Is.GreaterThan(0f), reagent.Id);
                Assert.That(reagent.LiquidHeatCapacity, Is.GreaterThan(0f), reagent.Id);
                Assert.That(reagent.GasHeatCapacity, Is.GreaterThan(0f), reagent.Id);
                Assert.That(reagent.LatentHeatOfFusion, Is.GreaterThan(0f), reagent.Id);
                Assert.That(reagent.LatentHeatOfVaporisation, Is.GreaterThan(0f), reagent.Id);
                Assert.That(reagent.FreezingPointKelvin, Is.LessThanOrEqualTo(reagent.BoilingPointKelvin), reagent.Id);
            }
        }

        [Test]
        public void EveryReagent_RoundTripsThroughItsIndex()
        {
            IReadOnlyList<ReagentDefinition> definitions = _registry.Definitions;
            for (int i = 0; i < definitions.Count; i++)
            {
                string id = definitions[i].Id;
                Assert.That(_registry.IndexOf(id), Is.EqualTo((ushort)i), id);
                Assert.That(_registry.Get((ushort)i), Is.SameAs(definitions[i]), id);
                Assert.That(_registry.IdOf((ushort)i), Is.EqualTo(id));
            }

            Assert.That(_registry.IndexOf("not_a_reagent"), Is.EqualTo(ReagentRegistry.None));
            Assert.That(_registry.Get(ReagentRegistry.None), Is.Null);
            Assert.That(_registry.IdOf(ReagentRegistry.None), Is.Null);
        }

        [Test]
        public void TheHash_FollowsIdsOrderAndGases()
        {
            using var same = new TestReagentRegistry("water", "blood");
            using var again = new TestReagentRegistry("water", "blood");
            using var reordered = new TestReagentRegistry("blood", "water");
            using var withGas = new TestReagentRegistry("water", "blood");
            TestReagentRegistry.SetField(withGas.Registry.Get(withGas["blood"]), "_gasForm", new ReagentGasForm(default, "B", default, false));

            Assert.That(same.Registry.ContentHash, Is.EqualTo(again.Registry.ContentHash));
            Assert.That(reordered.Registry.ContentHash, Is.Not.EqualTo(same.Registry.ContentHash));
            // The gas form was set after withGas built once (for the indexer); a rebuilt registry sees it.
            TestReagentRegistry.SetField(withGas.Registry, "_built", null);
            Assert.That(withGas.Registry.ContentHash, Is.Not.EqualTo(same.Registry.ContentHash));
        }

        // Atmos reads the substances subsystem's registry, and a container that starts before the hub is spawned (a dedicated
        // server's scene objects) reads the hub prefab's: the same asset the hash covers either way.
        [Test]
        public void BeforeTheHubIsUp_TheRegistryIsTheHubPrefabs()
        {
            Assert.That(SubstancesSubSystem.CurrentRegistry, Is.SameAs(ReagentContentHash.HubRegistry));
            Assert.That(ReagentContentHash.HubRegistry, Is.SameAs(_registry));
            Assert.That(SubstancesSubSystem.IndexOf("water"), Is.EqualTo(_registry.IndexOf("water")));
        }

        [Test]
        public void TheHandshake_SendsTheHubPrefabsRegistryHash()
        {
            Assert.That(ReagentContentHash.Current, Is.EqualTo(_registry.ContentHash));
            Assert.That(ReagentContentHash.Current, Is.Not.Zero);

            System.Func<uint> before = ProtocolVersion.ContentHashSource;
            try
            {
                ProtocolVersion.ContentHashSource = () => 42u;
                Assert.That(ProtocolVersion.ContentHash, Is.EqualTo(42u));
                ProtocolVersion.ContentHashSource = null;
                Assert.That(ProtocolVersion.ContentHash, Is.Zero);
            }
            finally
            {
                ProtocolVersion.ContentHashSource = before;
            }

            StringAssert.Contains("Content mismatch", ProtocolVersion.DescribeContentMismatch("0.30.0", "0.30.0", 90));
        }

        [Test]
        public void FloorKinds_AreRegistryIndicesPlusOne_AndFindTheSameReagentAfterAReorder()
        {
            var kinds = new FloorLiquidKinds(_registry.Definitions);
            ushort water = _registry.IndexOf(ReagentIds.Water);
            Assert.That(kinds.TryGetKind(ReagentIds.Water, out byte byId), Is.True);
            Assert.That(kinds.TryGetKind(water, out byte byIndex), Is.True);
            Assert.That(byIndex, Is.EqualTo(byId));
            Assert.That(byIndex, Is.EqualTo(water + 1));
            Assert.That(FloorLiquidKinds.ReagentOf(byIndex), Is.EqualTo(water));
            Assert.That(kinds.TryGetKind(_registry.IndexOf("oxygen"), out _), Is.False, "a gas lies on no floor");
            Assert.That(kinds.TryGetKind(ReagentRegistry.None, out _), Is.False);

            var reversed = new List<ReagentDefinition>(_registry.Definitions);
            reversed.Reverse();
            var reorderedKinds = new FloorLiquidKinds(reversed);
            Assert.That(reorderedKinds.TryGetKind(ReagentIds.Water, out byte moved), Is.True);
            Assert.That(reorderedKinds.Reagent(moved).Id, Is.EqualTo(ReagentIds.Water));
        }

        [Test]
        public void SavedGasMarkers_LoadByGasId_AfterTheGasesAreReordered()
        {
            var payload = new SavedGasMarkerChunkPayload
            {
                records = new[] { Marker(0.2f, 0.7f, 0f, 0.1f) },
                gasIds = new[] { "oxygen", "nitrogen", "carbon_dioxide", "plasma" },
            };

            GasMarkerRecord[] loaded = payload.RecordsFor(new[] { "plasma", "nitrogen", "oxygen", "carbon_dioxide" }, out int dropped);

            Assert.That(dropped, Is.Zero);
            Assert.That(loaded[0].GasFractions, Is.EqualTo(new[] { 0.1f, 0.7f, 0.2f, 0f, 0f, 0f }), "every slot atmos carries");
            Assert.That(payload.records[0].GasFractions, Is.EqualTo(new[] { 0.2f, 0.7f, 0f, 0.1f }), "the saved records stay as they were");
        }

        [Test]
        public void SavedGasMarkers_FromBeforePhaseOne_LoadInTheCoreOrder_AndUnknownGasesDrop()
        {
            var old = new SavedGasMarkerChunkPayload { records = new[] { Marker(0.2f, 0.8f, 0f, 0f) } };
            Assert.That(old.RecordsFor(AtmosGasTable.CoreReagentIds, out _)[0].GasFractions, Is.EqualTo(new[] { 0.2f, 0.8f, 0f, 0f }), "read as saved");

            var gone = new SavedGasMarkerChunkPayload
            {
                records = new[] { Marker(0.5f, 0f, 0f, 0f, 0.5f) },
                gasIds = new[] { "oxygen", "nitrogen", "carbon_dioxide", "plasma", "unobtainium" },
            };
            GasMarkerRecord[] loaded = gone.RecordsFor(AtmosGasTable.CoreReagentIds, out int dropped);
            Assert.That(dropped, Is.EqualTo(1));
            Assert.That(loaded[0].GasFractions, Is.EqualTo(new[] { 0.5f, 0f, 0f, 0f, 0f, 0f }));
        }

        [Test]
        public void TheContainerOnTheWire_CarriesAnIndexNotAString()
        {
            Assert.That(typeof(MixtureEntry).GetField(nameof(MixtureEntry.Reagent)).FieldType, Is.EqualTo(typeof(ushort)));
            Assert.That(typeof(MixtureEntry).GetFields(), Has.Length.EqualTo(2));
        }

        private static GasMarkerRecord Marker(params float[] fractions) => new()
        {
            Kind = GasMarkerKind.RoomAir,
            PressureKpa = AtmosConstants.StandardPressure,
            GasFractions = fractions,
        };
    }
}
