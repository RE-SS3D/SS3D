using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using SS3D.Systems.Liquids;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Tests.EditMode;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>
    /// Unit, prefab, conservation, and integration EditMode coverage for damageable handheld gas tanks and
    /// liquid storage tanks (welding fuel tank, water tank).
    /// </summary>
    public sealed class DamageableTanksTests
    {
        private const string OxygenTankPath = "Assets/Content/WorldObjects/Items/Functional/Generic/Tanks/OxygenTank.prefab";
        private const string EmergencyTankPath = "Assets/Content/WorldObjects/Items/Functional/Generic/Tanks/EmergencyOxygenTank.prefab";
        private const string PlasmaTankPath = "Assets/Content/WorldObjects/Items/Functional/Generic/Tanks/PlasmaTank.prefab";
        private const string FuelTankPath = "Assets/Content/WorldObjects/Furniture/Machines/Generic/Tanks/FuelTank.prefab";
        private const string WaterTankPath = "Assets/Content/WorldObjects/Furniture/Machines/Generic/Tanks/WaterTank.prefab";
        private const string CoreReagentRegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private List<GameObject> _instantiated;
        private SubstancesSubSystem _substances;

        [SetUp]
        public void SetUp() => _instantiated = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            if (_substances != null)
            {
                _substances.OnStopServer();
                SubSystems.Unregister(_substances);
                _substances = null;
            }

            foreach (GameObject go in _instantiated)
            {
                if (go != null)
                    Object.DestroyImmediate(go);
            }

            _instantiated.Clear();
        }

        [Test]
        public void HandheldTankRules_LeaksBelowHalfIntegrity_AndEscalatesWithDamageAndPunctures()
        {
            Assert.AreEqual(0f, HandheldTankRules.ComputeLeakRate(1f, 0, 600f), "intact unpunctured tank holds");
            Assert.AreEqual(0f, HandheldTankRules.ComputeLeakRate(0.5f, 0, 600f), "holds at exactly 50% integrity");

            float belowHalf = HandheldTankRules.ComputeLeakRate(0.4f, 0, 600f);
            float critical = HandheldTankRules.ComputeLeakRate(0.1f, 0, 600f);
            Assert.Greater(belowHalf, 0f, "begins leaking below 50% integrity (/tg/ tanks.dm)");
            Assert.Greater(critical, belowHalf, "leak rate increases as integrity deteriorates");

            float oneHole = HandheldTankRules.ComputeLeakRate(0.9f, 1, 600f);
            float threeHoles = HandheldTankRules.ComputeLeakRate(0.9f, 3, 600f);
            float wornThreeHoles = HandheldTankRules.ComputeLeakRate(0.2f, 3, 600f);
            Assert.Greater(oneHole, 0f, "puncture causes immediate directional leak");
            Assert.Greater(threeHoles, oneHole, "multiple punctures increase leakage");
            Assert.Greater(wornThreeHoles, threeHoles, "worsening integrity amplifies puncture leakage");
        }

        [Test]
        public void HandheldTankRules_OverpressureAndHeatStress_AndExplosiveThresholds()
        {
            Assert.AreEqual(0f, HandheldTankRules.ComputeStressDamagePerSecond(600f, 293.15f), "safe at room conditions");
            Assert.Greater(HandheldTankRules.ComputeStressDamagePerSecond(600f, 900f), 0f, "high heat damages casing");
            Assert.Greater(HandheldTankRules.ComputeStressDamagePerSecond(HandheldTankRules.LeakPressureKpa + 100f, 293.15f), 0f,
                "overpressure above 30 atm stresses casing");

            Assert.IsFalse(HandheldTankRules.ShouldExplodeOnDestroy(600f, 50f), "normal pressure destruction is non-explosive");
            Assert.IsTrue(HandheldTankRules.ShouldExplodeOnDestroy(HandheldTankRules.RupturePressureKpa + 50f, 50f),
                "overpressurized destruction causes explosive rupture");
            Assert.IsFalse(HandheldTankRules.ShouldExplodeOnDestroy(HandheldTankRules.FragmentPressureKpa + 500f, 0f),
                "empty tank cannot explosively rupture");

            Assert.IsTrue(HandheldTankRules.ShouldFragmentImmediately(HandheldTankRules.FragmentPressureKpa + 10f, 20f));
            Assert.IsFalse(HandheldTankRules.ShouldFragmentImmediately(HandheldTankRules.FragmentPressureKpa + 10f, 0f));

            HandheldTankRules.ComputeExplosiveRuptureBlast(HandheldTankRules.FragmentPressureKpa, 100f,
                out float yield, out float falloff, out _);
            Assert.Greater(yield, 35f);
            Assert.Greater(falloff, 0f);
        }

        [Test]
        public void LiquidLeakRules_ScalesWithPuncturesIntegrityAndFuelVolume()
        {
            Assert.AreEqual(0f, LiquidLeakRules.ComputeTotalRateMlPerSecond(1f, 0, false, false), "intact closed tank holds");
            Assert.AreEqual(0f, LiquidLeakRules.ComputeTotalRateMlPerSecond(0.1f, 4, true, true), "ruptured tank stops leaking");

            float oneHole = LiquidLeakRules.ComputeTotalRateMlPerSecond(0.8f, 1, false, false);
            float twoHoles = LiquidLeakRules.ComputeTotalRateMlPerSecond(0.8f, 2, false, false);
            float damagedTwoHoles = LiquidLeakRules.ComputeTotalRateMlPerSecond(0.2f, 2, false, false);
            float withTap = LiquidLeakRules.ComputeTotalRateMlPerSecond(0.2f, 2, true, false);
            Assert.Greater(oneHole, 0f);
            Assert.Greater(twoHoles, oneHole);
            Assert.Greater(damagedTwoHoles, twoHoles);
            Assert.Greater(withTap, damagedTwoHoles);

            float[] weights = LiquidLeakRules.ComputeRuptureWeights(5);
            float sum = 0f;
            for (int i = 0; i < weights.Length; i++)
                sum += weights[i];
            Assert.AreEqual(1f, sum, 1e-5f, "rupture weights conserve 100% of volume");

            ReagentRegistry registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(CoreReagentRegistryPath);
            Assert.IsNotNull(registry);
            registry.Initialize();

            ushort fuelId = registry.IndexOf(ReagentIds.WeldingFuel);
            ushort waterId = registry.IndexOf(ReagentIds.Water);
            ushort oilId = registry.IndexOf(ReagentIds.Oil);
            Assert.AreNotEqual(ReagentRegistry.None, fuelId);
            Assert.AreNotEqual(ReagentRegistry.None, waterId);
            Assert.AreNotEqual(ReagentRegistry.None, oilId);

            float fuelMl = LiquidLeakRules.ComputeFlammableVolumeMl(
                new[] { new MixtureEntry(fuelId, 3000f) }, registry, out float totalFuel, out float flashK);
            Assert.AreEqual(3000f, fuelMl, 0.01f);
            Assert.AreEqual(3000f, totalFuel, 0.01f);
            Assert.Less(flashK, 400f);
            Assert.IsTrue(LiquidLeakRules.CanExplodeOnIgnition(fuelMl, totalFuel));

            float oilMl = LiquidLeakRules.ComputeFlammableVolumeMl(
                new[] { new MixtureEntry(oilId, 2000f) }, registry, out float totalOil, out float oilFlashK);
            Assert.AreEqual(2000f, oilMl, 0.01f);
            Assert.AreEqual(2000f, totalOil, 0.01f);
            Assert.Greater(oilFlashK, flashK);
            Assert.Less(oilFlashK, FloorLiquidHeat.ProjectileIgniteKelvin);

            float waterMl = LiquidLeakRules.ComputeFlammableVolumeMl(
                new[] { new MixtureEntry(waterId, 5000f) }, registry, out float totalWater, out float waterFlash);
            Assert.AreEqual(0f, waterMl);
            Assert.IsTrue(float.IsPositiveInfinity(waterFlash));
            Assert.IsFalse(LiquidLeakRules.CanExplodeOnIgnition(waterMl, totalWater));
            Assert.IsFalse(LiquidLeakRules.CanExplodeOnIgnition(50f, 50f), "below minimum explosive fuel threshold");
            Assert.IsFalse(LiquidLeakRules.CanExplodeOnIgnition(500f, 5000f), "water-diluted mix does not explode");

            LiquidLeakRules.ComputeFuelBlast(500f, out float smallYield, out _, out bool smallSound);
            LiquidLeakRules.ComputeFuelBlast(5000f, out float fullYield, out _, out bool fullSound);
            Assert.Greater(fullYield, smallYield, "explosion strength depends on remaining fuel quantity");
            Assert.IsTrue(smallSound);
            Assert.IsFalse(fullSound);
        }

        [TestCase(OxygenTankPath)]
        [TestCase(EmergencyTankPath)]
        [TestCase(PlasmaTankPath)]
        public void HandheldTankPrefabs_AreWiredForDamageLeakageAndAudio(string prefabPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.IsNotNull(prefab, prefabPath);
            Assert.IsNotNull(prefab.GetComponent<GasTankItemExtension>(), $"{prefabPath}: GasTankItemExtension");
            Assert.IsNotNull(prefab.GetComponent<BreakableDevice>(), $"{prefabPath}: BreakableDevice");
            Assert.IsNotNull(prefab.GetComponent<GasTankDamageLink>(), $"{prefabPath}: GasTankDamageLink");
            Assert.IsNotNull(prefab.GetComponent<CanisterLeakVfx>(), $"{prefabPath}: CanisterLeakVfx");
            AmbientLoopSource loop = prefab.GetComponent<AmbientLoopSource>();
            Assert.IsNotNull(loop, $"{prefabPath}: AmbientLoopSource");
            Assert.AreEqual(AmbientLoopKind.GasLeak, loop.Kind);
        }

        [TestCase(FuelTankPath, ReagentIds.WeldingFuel)]
        [TestCase(WaterTankPath, ReagentIds.Water)]
        public void LiquidTankPrefabs_AreWiredForDamageLeakageTapAndReagent(string prefabPath, string expectedReagent)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.IsNotNull(prefab, prefabPath);
            Assert.IsNotNull(prefab.GetComponent<BreakableDevice>(), $"{prefabPath}: BreakableDevice");
            Assert.IsNotNull(prefab.GetComponent<LiquidContainerDamageLink>(), $"{prefabPath}: LiquidContainerDamageLink");

            SubstanceContainer container = prefab.GetComponentInChildren<SubstanceContainer>(true);
            Assert.IsNotNull(container, $"{prefabPath}: SubstanceContainer");
            Assert.IsNotNull(prefab.GetComponent<LeakableLiquidContainer>(), $"{prefabPath}: LeakableLiquidContainer on root");
            Assert.IsNotNull(prefab.GetComponent<LiquidLeakVfx>(), $"{prefabPath}: LiquidLeakVfx on root");
            Assert.IsNotNull(container.GetComponent<LiquidTapTargetForwarder>(), $"{prefabPath}: LiquidTapTargetForwarder on Body child");

            SerializedObject so = new(container);
            SerializedProperty initial = so.FindProperty("_initialMixture");
            Assert.GreaterOrEqual(initial.arraySize, 1);
            Assert.AreEqual(expectedReagent, initial.GetArrayElementAtIndex(0).FindPropertyRelative("ReagentId").stringValue);
        }

        [Test]
        public void HandheldOxygenTank_ShotPuncture_LeaksConservedOxygen_AndPreservesBreathing()
        {
            GameObject go = SpawnPrefab(OxygenTankPath);
            GasTankItemExtension tank = go.GetComponent<GasTankItemExtension>();
            BreakableDevice device = go.GetComponent<BreakableDevice>();
            go.GetComponent<GasTankDamageLink>().Bind();
            tank.ServerInitialize();

            using AtmosSimulation turf = CreateAirSim(out TileCoord cell);
            AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(turf);
            float initialTankO2 = tank.Contents.OxygenMoles;
            float initialRoomO2 = turf.GetMoles(cell, AtmosConstants.Oxygen);

            // Intact tank releases nothing.
            Assert.AreEqual(0f, tank.ServerTickAt(cells, cell, AtmosConstants.TickInterval));
            Assert.AreEqual(initialTankO2, tank.Contents.OxygenMoles, 1e-4f);

            // Shoot the tank: punches a hole and leaks real oxygen into the tile.
            Vector3 hitPoint = go.transform.position + new Vector3(0.1f, 0.2f, 0f);
            Assert.IsTrue(device.ServerApplyDamage(6.8f, StructuralDamageSource.Ranged, hitPoint, Vector3.right,
                StructuralDamageKind.Piercing));
            Assert.AreEqual(1, tank.Holes.Count);

            float leaked = 0f;
            for (int i = 0; i < 10; i++)
                leaked += tank.ServerTickAt(cells, cell, AtmosConstants.TickInterval);

            Assert.Greater(leaked, 0f, "punctured oxygen tank leaks into atmosphere");
            Assert.Greater(tank.LeakFlow, 0f, "synced leak flow drives jets");
            Assert.IsTrue(tank.IsLoopRunning, "hiss loop runs while leaking");

            float roomO2Delta = turf.GetMoles(cell, AtmosConstants.Oxygen) - initialRoomO2;
            float tankO2Delta = initialTankO2 - tank.Contents.OxygenMoles;
            Assert.AreEqual(tankO2Delta, roomO2Delta, 0.01f, "oxygen moles strictly conserved between tank and tile");

            // Breathing still draws from the leaking tank while gas remains.
            float beforeBreath = tank.Contents.OxygenMoles;
            tank.ServerDraw(0.5f);
            Assert.AreEqual(beforeBreath - 0.5f, tank.Contents.OxygenMoles, 0.001f);
        }

        [Test]
        public void HandheldPlasmaTank_Destroyed_ReleasesAllRemainingPlasma_AndEmptyTankDoesNothing()
        {
            GameObject go = SpawnPrefab(PlasmaTankPath);
            GasTankItemExtension tank = go.GetComponent<GasTankItemExtension>();
            BreakableDevice device = go.GetComponent<BreakableDevice>();
            go.GetComponent<GasTankDamageLink>().Bind();
            tank.ServerInitialize();

            using AtmosSimulation turf = CreateAirSim(out TileCoord cell);
            AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(turf);
            float initialPlasma = tank.Contents.PlasmaMoles;
            Assert.Greater(initialPlasma, 10f);

            // Destroy the tank with heavy unresisted damage.
            device.ServerApplyDamage(100f, StructuralDamageSource.Blast);
            Assert.IsTrue(device.IsBroken);
            Assert.IsTrue(tank.IsBurst);
            Assert.IsTrue(tank.IsEmpty);

            float dumped = tank.ServerTickAt(cells, cell, AtmosConstants.TickInterval);
            Assert.AreEqual(initialPlasma, dumped, 0.01f, "all remaining plasma released on destruction");
            Assert.AreEqual(initialPlasma, turf.GetMoles(cell, AtmosConstants.Plasma), 0.01f);

            // Subsequent ticks release nothing more.
            Assert.AreEqual(0f, tank.ServerTickAt(cells, cell, AtmosConstants.TickInterval));
            Assert.AreEqual(initialPlasma, turf.GetMoles(cell, AtmosConstants.Plasma), 0.01f);
        }

        [Test]
        public void HandheldTank_Overheated_BuildsOverpressure_AndTriggersRuptureEvent()
        {
            GameObject go = SpawnPrefab(EmergencyTankPath);
            GasTankItemExtension tank = go.GetComponent<GasTankItemExtension>();
            BreakableDevice device = go.GetComponent<BreakableDevice>();
            go.GetComponent<GasTankDamageLink>().Bind();
            tank.ServerInitialize();

            bool overpressureFired = false;
            tank.OnServerOverpressureRupture += (_, _) => overpressureFired = true;

            using AtmosSimulation turf = CreateAirSim(out TileCoord cell);
            AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(turf);
            // Heat internal gas past fragmentation pressure (>40 atm on a 10 atm emergency tank at >1200 K).
            MatterSite site = MatterSite.Tank(cells.Ledger.Holders(MatterSiteKind.Tank).Register(tank));
            Assert.IsTrue(tank.TryGetHeat(out float kelvin, out float capacity));
            cells.Ledger.HeatNow(MatterSite.External(MatterAccount.Admin), site, (1400f - kelvin) * capacity);
            Assert.AreEqual(1400f, tank.Contents.Temperature, 0.5f);

            tank.ServerTickAt(cells, cell, AtmosConstants.TickInterval);
            Assert.IsTrue(overpressureFired, "excessive internal pressure triggers overpressure rupture");
            Assert.IsTrue(tank.IsBurst);
            Assert.IsTrue(device.IsBroken);
        }

        [Test]
        public void WaterTank_PunctureTapAndRupture_ConserveVolumeAndPreventDuplication()
        {
            GameObject go = SpawnPrefab(WaterTankPath);
            BreakableDevice device = go.GetComponent<BreakableDevice>();
            SubstanceContainer container = go.GetComponentInChildren<SubstanceContainer>(true);
            LeakableLiquidContainer leak = go.GetComponent<LeakableLiquidContainer>();
            go.GetComponent<LiquidContainerDamageLink>().Bind();

            Fill(container, 5000f, ReagentIds.Water, 5000f);

            // Puncture via ranged shot.
            Vector3 hitPoint = go.transform.position + new Vector3(0.25f, 0.35f, 0f);
            Assert.IsTrue(device.ServerApplyDamage(6.8f, StructuralDamageSource.Ranged, hitPoint, Vector3.right,
                StructuralDamageKind.Piercing));
            Assert.AreEqual(1, leak.Holes.Count);
            float afterInitialSplash = container.CurrentVolumeMl;
            Assert.Less(afterInitialSplash, 5000f, "puncture impact splashes a small conserved volume");

            // Step continuous leakage and confirm strictly conserved volume decrease.
            Assert.IsTrue(leak.ServerStepLeak(0.5f));
            float afterLeak = container.CurrentVolumeMl;
            Assert.Less(afterLeak, afterInitialSplash);

            // Open tap and move tank: releases additional liquid cleanly.
            Assert.IsTrue(leak.ServerSetTapOpen(true));
            Assert.IsTrue(leak.IsTapOpen);
            go.transform.position += Vector3.forward * 0.5f;
            Assert.IsTrue(leak.ServerStepLeak(0.1f));
            Assert.Less(container.CurrentVolumeMl, afterLeak, "moving with open tap dispenses liquid");

            // Rupture once drains remaining contents; calling rupture again returns nothing (zero duplication).
            float beforeRupture = container.CurrentVolumeMl;
            Assert.AreEqual(beforeRupture, leak.ServerRupture(1f), 0.05f, "rupture releases exact remaining volume");
            Assert.IsTrue(container.IsEmpty);
            Assert.IsTrue(leak.IsRuptured);

            Assert.AreEqual(0f, leak.ServerRupture(1f), "ruptured empty tank cannot duplicate liquid");
            ushort water = _substances.Registry.IndexOf(ReagentIds.Water);
            Assert.AreEqual(0d, _substances.Ledger.Census(water), 0.01d, "every mole that left is booked");
            Assert.IsFalse(leak.ServerStepLeak(1f), "empty ruptured tank stops ticking");
        }

        [Test]
        public void LiquidLeakRunner_DrainingTankDoesNotRemoveAnotherActiveTank()
        {
            GameObject drainingGo = SpawnPrefab(WaterTankPath);
            SubstanceContainer drainingContents = drainingGo.GetComponentInChildren<SubstanceContainer>(true);
            LeakableLiquidContainer drainingLeak = drainingGo.GetComponent<LeakableLiquidContainer>();
            Fill(drainingContents, 20f, ReagentIds.Water, 20f);
            Assert.IsTrue(drainingLeak.ServerSetTapOpen(true));

            GameObject continuingGo = SpawnPrefab(WaterTankPath);
            SubstanceContainer continuingContents = continuingGo.GetComponentInChildren<SubstanceContainer>(true);
            LeakableLiquidContainer continuingLeak = continuingGo.GetComponent<LeakableLiquidContainer>();
            Fill(continuingContents, 5000f, ReagentIds.Water, 5000f);
            Assert.IsTrue(continuingLeak.ServerSetTapOpen(true));

            LiquidLeakRunner.StepActive(1f);

            Assert.IsTrue(drainingContents.IsEmpty);
            Assert.Less(continuingContents.CurrentVolumeMl, 5000f);
            float afterFirstStep = continuingContents.CurrentVolumeMl;

            LiquidLeakRunner.StepActive(1f);

            Assert.Less(continuingContents.CurrentVolumeMl, afterFirstStep,
                "the other active tank remains registered and continues leaking");
        }

        [Test]
        public void FuelTank_ColdMeleeLeaks_HeatOrShotDetonatesOnce_AndEmptyNeverDetonates()
        {
            ReagentRegistry registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(CoreReagentRegistryPath);
            registry.Initialize();

            // 1. Cold blade melee hit punctures fuel tank without detonating.
            GameObject meleeGo = SpawnPrefab(FuelTankPath);
            BreakableDevice meleeDevice = meleeGo.GetComponent<BreakableDevice>();
            SubstanceContainer meleeContainer = meleeGo.GetComponentInChildren<SubstanceContainer>(true);
            LeakableLiquidContainer meleeLeak = meleeGo.GetComponent<LeakableLiquidContainer>();
            meleeGo.GetComponent<LiquidContainerDamageLink>().Bind();
            Fill(meleeContainer, 5000f, ReagentIds.WeldingFuel, 5000f);

            Assert.IsTrue(meleeDevice.ServerApplyDamage(4f, StructuralDamageSource.Melee,
                meleeGo.transform.position + Vector3.right * 0.3f, Vector3.right, StructuralDamageKind.Slash));
            Assert.IsFalse(meleeLeak.IsRuptured, "cold melee hit does not ignite fuel tank");
            Assert.AreEqual(1, meleeLeak.Holes.Count, "piercing/slash melee hit punctures fuel tank to leak flammable fuel");

            // 2. Heat exposure >= 330 K detonates a filled fuel tank exactly once.
            GameObject fireGo = SpawnPrefab(FuelTankPath);
            BreakableDevice fireDevice = fireGo.GetComponent<BreakableDevice>();
            SubstanceContainer fireContainer = fireGo.GetComponentInChildren<SubstanceContainer>(true);
            LeakableLiquidContainer fireLeak = fireGo.GetComponent<LeakableLiquidContainer>();
            LiquidContainerDamageLink fireLink = fireGo.GetComponent<LiquidContainerDamageLink>();
            fireLink.Bind();
            Fill(fireContainer, 5000f, ReagentIds.WeldingFuel, 5000f);

            Assert.IsFalse(fireLink.ServerExposeHeat(310f, registry), "below welding fuel flash point (330 K)");
            Assert.IsTrue(fireLink.ServerExposeHeat(1000f, registry), "fire exposure detonates welding fuel tank");
            Assert.IsTrue(fireLeak.IsRuptured);
            Assert.IsTrue(fireDevice.IsBroken);
            Assert.IsTrue(fireContainer.IsEmpty);
            Assert.IsFalse(fireLink.ServerExposeHeat(1000f, registry), "cannot detonate twice");
            Assert.IsFalse(fireLink.ServerOnIgnitionHazard(registry), "HazardOccurred ignition cannot duplicate detonation");

            // 3. Empty fuel tank cannot detonate from fire or ignition hazard.
            GameObject emptyGo = SpawnPrefab(FuelTankPath);
            SubstanceContainer emptyContainer = emptyGo.GetComponentInChildren<SubstanceContainer>(true);
            LiquidContainerDamageLink emptyLink = emptyGo.GetComponent<LiquidContainerDamageLink>();
            emptyLink.Bind();
            emptyContainer.Init(5000f, false);

            Assert.IsFalse(emptyLink.ServerExposeHeat(1000f, registry), "empty fuel tank cannot explode from fire");
            Assert.IsFalse(emptyLink.ServerOnIgnitionHazard(registry), "empty fuel tank ignores ignition hazard");
        }

        [Test]
        public void FuelTank_MatterContainerHeat_PreservesTempThroughLeak_AndFlashHazardDetonatesOnce()
        {
            ReagentRegistry registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(CoreReagentRegistryPath);
            registry.Initialize();
            ushort fuelId = registry.IndexOf(ReagentIds.WeldingFuel);
            ushort oilId = registry.IndexOf(ReagentIds.Oil);

            GameObject go = SpawnPrefab(FuelTankPath);
            BreakableDevice device = go.GetComponent<BreakableDevice>();
            SubstanceContainer container = go.GetComponentInChildren<SubstanceContainer>(true);
            LeakableLiquidContainer leak = go.GetComponent<LeakableLiquidContainer>();
            LiquidContainerDamageLink link = go.GetComponent<LiquidContainerDamageLink>();
            link.Bind();

            Fill(container, 5000f, ReagentIds.WeldingFuel, 1500f, 300f);
            container.Add(MatterAccount.Admin, oilId, 500f, 300f);

            float tempBeforeLeak = container.TemperatureKelvin;
            float heatCapBeforeLeak = container.HeatCapacity;
            Assert.Greater(tempBeforeLeak, SubstanceConstants.DefaultAmbientKelvin,
                "warm reagents raise container temperature above vessel ambient");
            Assert.LessOrEqual(tempBeforeLeak, 300.1f);
            Assert.Greater(heatCapBeforeLeak, ContainerHeat.VesselHeatCapacity(5000f),
                "reagents add real heat capacity to the vessel");

            // Puncture and leak: ContainerHeat stays consistent (temperature preserved, heat capacity drops with lost mass).
            Assert.IsTrue(leak.ServerPuncture(go.transform.position + Vector3.right * 0.25f, Vector3.right));
            Assert.IsTrue(leak.ServerStepLeak(0.5f));
            Assert.AreEqual(tempBeforeLeak, container.TemperatureKelvin, 0.5f, "leaking preserves remaining liquid temperature");
            Assert.Less(container.HeatCapacity, heatCapBeforeLeak, "leaking reduces container heat capacity with lost mass");

            // Adding hot fuel pushes the container past welding fuel's flash point (330 K), triggering
            // SubstanceContainer's Ignition hazard -> LiquidContainerDamageLink detonates exactly once.
            int ignitionHazards = 0;
            void OnHazard(SubstanceContainer c, HazardKind kind, Vector3 _)
            {
                if (c == container && kind == HazardKind.Ignition)
                    ignitionHazards++;
            }

            SubstanceContainer.HazardOccurred += OnHazard;
            try
            {
                container.Add(MatterAccount.Admin, fuelId, 2000f, 500f);
            }
            finally
            {
                SubstanceContainer.HazardOccurred -= OnHazard;
            }

            Assert.AreEqual(1, ignitionHazards, "crossing flash point raises Ignition hazard once");
            Assert.IsTrue(leak.IsRuptured, "flash-point Ignition hazard detonates flammable tank");
            Assert.IsTrue(device.IsBroken);
            Assert.IsTrue(container.IsEmpty, "detonation drains contents once with zero duplication");
            Assert.IsFalse(link.ServerOnIgnitionHazard(registry), "subsequent hazard calls cannot duplicate detonation");
            Assert.IsFalse(link.ServerExposeHeat(1000f, registry), "subsequent heat exposure cannot duplicate detonation");
        }

        [Test]
        public void FloorLiquidHeat_ProjectileImpact_IgnitesFuelAndOil_WithoutTouchingAtmosOrWaterOrHighHits()
        {
            ReagentRegistry registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(CoreReagentRegistryPath);
            registry.Initialize();
            FloorLiquidKinds kinds = new(registry.Definitions);
            Assert.IsTrue(kinds.TryGetKind(ReagentIds.WeldingFuel, out byte fuelKind));
            Assert.IsTrue(kinds.TryGetKind(ReagentIds.Oil, out byte oilKind));
            Assert.IsTrue(kinds.TryGetKind(ReagentIds.Water, out byte waterKind));

            FakeFloorTerrain terrain = new();
            terrain.Floor(0, 0, 6, 0);
            FakeAir air = new();
            FloorLiquidTiles tiles = new(terrain, new FakeFloorLiquidGrid(terrain), kinds.Traits, 1.2f, 0.12f);
            FloorLiquidHeat heat = new(tiles, kinds.Traits, kinds.Points, air);

            TileCoord fuelTile = new(0, 0, 0);
            TileCoord oilTile = new(0, 2, 0);
            TileCoord waterTile = new(0, 4, 0);
            TileCoord dilutedTile = new(0, 6, 0);

            Assert.IsTrue(tiles.Pour(fuelTile, Vector2.zero, 0f, new FloorLiquidMix(fuelKind, 1.0f)));
            Assert.IsTrue(tiles.Pour(oilTile, Vector2.zero, 0f, new FloorLiquidMix(oilKind, 1.0f)));
            Assert.IsTrue(tiles.Pour(waterTile, Vector2.zero, 0f, new FloorLiquidMix(waterKind, 1.0f)));
            FloorLiquidMix diluted = new(fuelKind, 0.4f);
            diluted.TryAdd(waterKind, 0.8f);
            Assert.IsTrue(tiles.Pour(dilutedTile, Vector2.zero, 0f, diluted));

            int atmosExposures = 0;
            void CountAtmos(AtmosSimulation _, TileCoord __, float ___) => atmosExposures++;
            AtmosIgnition.Exposed += CountAtmos;
            try
            {
                Assert.IsFalse(heat.ExposeProjectileImpact(fuelTile, 1.2f), "high wall impact does not ignite floor puddle");
                Assert.IsFalse(heat.IsBurning(fuelTile));

                Assert.IsTrue(heat.ExposeProjectileImpact(fuelTile, 0.02f), "floor bullet impact ignites welding fuel puddle");
                Assert.IsTrue(heat.IsBurning(fuelTile));

                Assert.IsTrue(heat.ExposeProjectileImpact(oilTile, 0.02f), "floor bullet impact ignites oil puddle (/tg/ fuel_pool parity)");
                Assert.IsTrue(heat.IsBurning(oilTile));

                Assert.IsFalse(heat.ExposeProjectileImpact(waterTile, 0.02f), "bullet impact never ignites water");
                Assert.IsFalse(heat.IsBurning(waterTile));

                Assert.IsFalse(heat.ExposeProjectileImpact(dilutedTile, 0.02f), "water-diluted fuel does not ignite");
                Assert.IsFalse(heat.IsBurning(dilutedTile));

                Assert.AreEqual(0, atmosExposures, "floor projectile ignition stays strictly separate from AtmosIgnition");
            }
            finally
            {
                AtmosIgnition.Exposed -= CountAtmos;
            }

            Assert.IsTrue(RangedShotResolver.IsDamagingProjectile(RangedWeaponProfile.M4));
            Assert.IsTrue(RangedShotResolver.IsDamagingProjectile(RangedWeaponProfile.LaserRifle));
            Assert.IsFalse(RangedShotResolver.IsDamagingProjectile(RangedWeaponProfile.Taser), "non-damaging stun projectile does not ignite fuel");
        }

        private sealed class FakeAir : IFloorLiquidAir
        {
            public float TemperatureAt(TileCoord tile) => AtmosConstants.StandardTemperature;
            public float OxygenAt(TileCoord tile) => AtmosConstants.StationOxygenMoles;
            public float PressureAt(TileCoord tile) => AtmosConstants.StandardPressure;
            public Vector2 WindAt(TileCoord tile) => Vector2.zero;
            public void Burnt(TileCoord tile, float litres) { }
        }

        // A server's substances and ledger, then the container on it with its liquid from the admin account.
        private void Fill(SubstanceContainer container, float capacityMl, string reagentId, float volumeMl, float kelvin = float.NaN)
        {
            if (_substances == null)
            {
                var holder = new GameObject("Substances");
                _instantiated.Add(holder);
                _substances = holder.AddComponent<SubstancesSubSystem>();
                var serialized = new SerializedObject(_substances);
                serialized.FindProperty("_registry").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(CoreReagentRegistryPath);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                SubSystems.Register(_substances);
                _substances.RebuildResolver();
                _substances.OnStartServer();
            }

            container.Init(capacityMl, false);
            _substances.RegisterContainer(container);
            ushort reagent = _substances.Registry.IndexOf(reagentId);
            Assert.AreEqual(volumeMl, container.Add(MatterAccount.Admin, reagent, volumeMl, kelvin), 0.1f, $"filled with {reagentId}");
        }

        private GameObject SpawnPrefab(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            GameObject instance = Object.Instantiate(prefab);
            _instantiated.Add(instance);
            return instance;
        }

        private AtmosSimulation CreateAirSim(out TileCoord cell)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, new Vector3(5, 0, 5));
            AtmosSimulation turf = new(context.Query, context.Map.MapId, AtmosConstants.DefaultGasCount);
            turf.CreateChunk(new TileChunkRef { MapId = context.Map.MapId, ChunkKey = Vector2Int.zero, Origin = Vector3.zero });
            cell = new TileCoord(context.Map.MapId, 5, 5);
            turf.UpdateCell(cell);
            return turf;
        }
    }
}
