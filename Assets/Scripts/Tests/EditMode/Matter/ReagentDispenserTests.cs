using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Electricity;
using SS3D.Systems.Substances;
using SS3D.Tests;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The reagent dispenser (liquid-transfer-foundation PR3, /tg/ <c>chem_dispenser.dm</c>): a tap pours the vessel's amount,
    /// or the room it has left, from the station's supply through the ledger; it refuses unpowered, full or short of charge;
    /// each mL costs its store energy, which power refills. On a server's substances and ledger, with no network.
    /// </summary>
    public sealed class ReagentDispenserTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private readonly List<GameObject> _objects = new();
        private SubstancesSubSystem _substances;

        [SetUp]
        public void SetUp()
        {
            var holder = new GameObject("Substances");
            _objects.Add(holder);
            _substances = holder.AddComponent<SubstancesSubSystem>();
            var serialized = new SerializedObject(_substances);
            serialized.FindProperty("_registry").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            SubSystems.Register(_substances);
            _substances.RebuildResolver();
            _substances.OnStartServer();
        }

        [TearDown]
        public void TearDown()
        {
            _substances.OnStopServer();
            SubSystems.Unregister(_substances);
            foreach (GameObject go in _objects)
            {
                Object.DestroyImmediate(go);
            }

            _objects.Clear();
        }

        [Test]
        public void PourIsTheStepCappedByTheRoom()
        {
            Assert.AreEqual(10f, DispenserRules.PourMl(10f, 50f));
            Assert.AreEqual(5f, DispenserRules.PourMl(10f, 5f));
            Assert.AreEqual(0f, DispenserRules.PourMl(10f, 0f), "a full vessel takes nothing");
        }

        [Test]
        public void TheStoreRefillsToFullAndNoFurther()
        {
            Assert.AreEqual(3000f, DispenserRules.Recharged(0f, 100_000f, 300f, 10f));
            Assert.AreEqual(100_000f, DispenserRules.Recharged(99_000f, 100_000f, 300f, 10f));
            Assert.AreEqual(10f, DispenserRules.AffordableMl(1000f, 100f));
        }

        [Test]
        public void ATapPoursTheVesselsAmountFromSupply()
        {
            ReagentDispenser dispenser = Dispenser("water", "precursor_a");
            SubstanceContainer beaker = Vessel(50f, new[] { 5, 10 }, defaultStep: 1);
            PrivateFields.Set(dispenser, "_vessel", beaker);
            ushort water = Index("water");
            double census = _substances.Ledger.Census(water);

            float added = dispenser.ServerDispense(0);

            Assert.AreEqual(10f, added, 0.01f);
            Assert.AreEqual(10f, beaker.GetVolume(water), 0.01f);
            Assert.AreEqual(census, _substances.Ledger.Census(water), 1e-4d, "the supply account books what the beaker gained");
            Assert.AreEqual(100_000f - 10f * 100f, dispenser.ChargeJoules, 0.5f, "100 J a mL");
            Assert.IsFalse(PowerOf(dispenser).isIdle, "short of full, it draws to refill");
        }

        [Test]
        public void ATapFillsOnlyTheRoomLeft()
        {
            ReagentDispenser dispenser = Dispenser("water");
            SubstanceContainer beaker = Vessel(50f, new[] { 10 });
            beaker.Add(MatterAccount.Admin, Index("water"), 45f);
            PrivateFields.Set(dispenser, "_vessel", beaker);

            Assert.AreEqual(5f, dispenser.ServerDispense(0), 0.01f);
            Assert.AreEqual(0f, dispenser.ServerDispense(0), "full now");
        }

        [Test]
        public void UnpoweredItPoursNothing()
        {
            ReagentDispenser dispenser = Dispenser("water");
            PowerOf(dispenser).PowerStatus = PowerStatus.Inactive;
            SubstanceContainer beaker = Vessel(50f, new[] { 10 });
            PrivateFields.Set(dispenser, "_vessel", beaker);

            Assert.AreEqual(0f, dispenser.ServerDispense(0));
            Assert.IsTrue(beaker.IsEmpty);
        }

        [Test]
        public void APressItsStoreCantPayForPoursNothing()
        {
            ReagentDispenser dispenser = Dispenser("water");
            PrivateFields.Set(dispenser, "_chargeJoules", 500f);
            SubstanceContainer beaker = Vessel(50f, new[] { 10 });
            PrivateFields.Set(dispenser, "_vessel", beaker);

            Assert.AreEqual(0f, dispenser.ServerDispense(0), "5 mL of charge for a 10 mL press: /tg/ refuses it whole");
            Assert.IsTrue(beaker.IsEmpty);
            Assert.AreEqual(500f, dispenser.ChargeJoules, 0.01f);
        }

        [Test]
        public void PowerRefillsTheStoreThenIdles()
        {
            ReagentDispenser dispenser = Dispenser("water");
            PrivateFields.Set(dispenser, "_chargeJoules", 0f);

            dispenser.ServerRecharge(10f);
            Assert.AreEqual(3000f, dispenser.ChargeJoules, 0.01f, "300 W for 10 s");
            Assert.IsFalse(PowerOf(dispenser).isIdle);

            dispenser.ServerRecharge(1000f);
            Assert.AreEqual(100_000f, dispenser.ChargeJoules, 0.01f);
            Assert.IsTrue(PowerOf(dispenser).isIdle, "full, it draws only its idle load");
        }

        [Test]
        public void UnpoweredTheStoreDoesntRefill()
        {
            ReagentDispenser dispenser = Dispenser("water");
            PrivateFields.Set(dispenser, "_chargeJoules", 0f);
            PowerOf(dispenser).PowerStatus = PowerStatus.Inactive;

            dispenser.ServerRecharge(10f);

            Assert.AreEqual(0f, dispenser.ChargeJoules);
        }

        [Test]
        public void ASealedOrUnrefillableVesselIsRefused()
        {
            Assert.IsTrue(ReagentDispenser.Accepts(Vessel(50f, new[] { 10 })));
            Assert.IsFalse(ReagentDispenser.Accepts(Vessel(50f, new[] { 10 }, startsOpen: false)), "a sealed can");
            Assert.IsFalse(ReagentDispenser.Accepts(Vessel(50f, new[] { 10 }, refillable: false)), "a tank");
        }

        [Test]
        public void AnUnknownTapPoursNothing()
        {
            // The dispenser logs the unknown tap as an error. Whether that reaches Unity depends on an earlier test having
            // called LogManager.Initialize (Serilog is silent until then), so neither Expect nor its absence holds in every order.
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            ReagentDispenser dispenser = Dispenser("not_a_reagent");
            SubstanceContainer beaker = Vessel(50f, new[] { 10 });
            PrivateFields.Set(dispenser, "_vessel", beaker);

            Assert.AreEqual(ReagentRegistry.None, dispenser.TapReagent(0));
            Assert.AreEqual(0f, dispenser.ServerDispense(0));
            Assert.IsTrue(beaker.IsEmpty);
        }

        [Test]
        public void ThePanelReadsItsTapsChargeAndVessel()
        {
            ReagentDispenser dispenser = Dispenser("water", "precursor_a");
            SubstanceContainer beaker = Vessel(50f, new[] { 5, 10 }, defaultStep: 1);
            PrivateFields.Set(dispenser, "_vessel", beaker);
            dispenser.ServerDispense(1);

            ReagentDispenserInterfaceSnapshot snapshot = ReagentDispenserInterfaceController.Snapshot(dispenser, false, "Chem", 1, 10f);

            Assert.AreEqual(2, snapshot.Taps.Length);
            Assert.AreEqual(dispenser.TapName(1), snapshot.Taps[1].Name);
            Assert.AreEqual(990f, snapshot.ChargeMl, 0.01f, "1000 mL a full store, 10 poured");
            Assert.AreEqual(1000f, snapshot.StoreMl, 0.01f);
            Assert.AreEqual(3f, snapshot.RefillMlPerSecond, 0.001f, "300 W at 100 J a mL");
            Assert.IsTrue(snapshot.HasVessel);
            Assert.IsTrue(snapshot.VesselOpen);
            Assert.AreEqual(50f, snapshot.CapacityMl, 0.01f);
            Assert.AreEqual(10f, snapshot.VolumeMl, 0.01f);
            CollectionAssert.AreEqual(new[] { 5, 10 }, snapshot.StepsMl);
            Assert.AreEqual(1, snapshot.StepIndex);
            Assert.AreEqual(1, snapshot.Contents.Length);
            Assert.AreEqual(dispenser.TapName(1), snapshot.Contents[0].Name);
            Assert.AreEqual(10f, snapshot.Contents[0].Ml, 0.01f);
            Assert.AreEqual(1, snapshot.PouredTap);
        }

        [Test]
        public void WithNoVesselThePanelShowsAnEmptySlot()
        {
            ReagentDispenserInterfaceSnapshot snapshot =
                ReagentDispenserInterfaceController.Snapshot(Dispenser("water"), true, "Bar", -1, 0f);

            Assert.IsFalse(snapshot.HasVessel);
            Assert.IsTrue(snapshot.Drinks);
            Assert.AreEqual(0, snapshot.StepsMl.Length);
            Assert.AreEqual(0, snapshot.Contents.Length);
        }

        [TestCase("Assets/Content/WorldObjects/Furniture/Machines/Medical/ChemicalDispenser.prefab", 25, 0f)]
        [TestCase("Assets/Content/WorldObjects/Furniture/Machines/Kitchen/TableBoozeDispenser.prefab", 25, 274.5f)]
        [TestCase("Assets/Content/WorldObjects/Furniture/Machines/Kitchen/TableSodaDispenser.prefab", 25, 274.5f)]
        public void EachDispenserPrefabHasItsSlotTapsAndPower(string path, int taps, float kelvin)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            ReagentDispenser dispenser = prefab.GetComponent<ReagentDispenser>();
            Assert.IsNotNull(dispenser, "the dispenser");
            Assert.IsNotNull(dispenser.VesselSlot, "its vessel slot");
            Assert.IsNotNull(prefab.GetComponent<MachinePowerConsumer>(), "machine power");
            ReagentDispenserInterfaceController panel = prefab.GetComponent<ReagentDispenserInterfaceController>();
            Assert.IsNotNull(panel, "its panel");
            Assert.AreEqual(kelvin > 0f, new SerializedObject(panel).FindProperty("_drinks").boolValue, "the drinks one wears the bar's panel");
            var serialized = new SerializedObject(dispenser);
            Assert.AreEqual(taps, serialized.FindProperty("_tapIds").arraySize);
            Assert.AreEqual(kelvin, serialized.FindProperty("_dispenseKelvin").floatValue, 0.01f);
            for (int i = 0; i < taps; i++)
            {
                Assert.AreNotEqual(ReagentRegistry.None, dispenser.TapReagent(i), $"tap {i} is a known reagent");
            }
        }

        private ReagentDispenser Dispenser(params string[] taps)
        {
            var go = new GameObject("Dispenser");
            _objects.Add(go);
            ReagentDispenser dispenser = go.AddComponent<ReagentDispenser>();
            PrivateFields.Set(dispenser, "_tapIds", taps);
            PowerOf(dispenser).PowerStatus = PowerStatus.Powered;
            return dispenser;
        }

        private static MachinePowerConsumer PowerOf(ReagentDispenser dispenser) => dispenser.GetComponent<MachinePowerConsumer>();

        private SubstanceContainer Vessel(float capacityMl, int[] steps, int defaultStep = 0, bool startsOpen = true, bool refillable = true)
        {
            var go = new GameObject("Vessel");
            _objects.Add(go);
            SubstanceContainer container = go.AddComponent<SubstanceContainer>();
            var serialized = new SerializedObject(container);
            serialized.FindProperty("_startsOpen").boolValue = startsOpen;
            serialized.FindProperty("_refillable").boolValue = refillable;
            serialized.FindProperty("_defaultStepIndex").intValue = defaultStep;
            SerializedProperty list = serialized.FindProperty("_transferStepsMl");
            list.arraySize = steps.Length;
            for (int i = 0; i < steps.Length; i++)
            {
                list.GetArrayElementAtIndex(i).intValue = steps[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            container.Init(capacityMl, false);
            _substances.RegisterContainer(container);
            return container;
        }

        private ushort Index(string reagentId) => _substances.Registry.IndexOf(reagentId);
    }
}
