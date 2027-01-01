using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Electricity;
using SS3D.Systems.Substances;
using SS3D.Tests;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The chemical heater, the ChemMaster's packing, pills and dissolved gases (chemistry.md §2, §9, §10), on a server's
    /// substances and ledger and a room of still air, with no network.
    /// </summary>
    public sealed class ChemistMachineTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const float Room = 293.15f;

        private static readonly HashSet<ushort> NothingOff = new();

        private readonly List<GameObject> _objects = new();
        private readonly StillRoom _air = new();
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

            // The room: a vessel so big that nothing here warms it.
            _air.Site = Vessel(1e7f).Site;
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
        public void TheHeater_ClosesATenthOfTheGapASecond_BothWays_AndSettles()
        {
            Assert.That(HeaterRules.Step(300f, 400f, 1f), Is.EqualTo(310f).Within(0.01f));
            Assert.That(HeaterRules.Step(400f, 300f, 1f), Is.EqualTo(390f).Within(0.01f));
            Assert.That(HeaterRules.Step(399.2f, 400f, 1f), Is.EqualTo(400f));
            Assert.That(HeaterRules.ClampTarget(999), Is.EqualTo(300));
            Assert.That(HeaterRules.ClampTarget(-999), Is.EqualTo(-20));
        }

        [Test]
        public void TheHeater_BringsASmallBeakerTo207_InARealRoom_AndHoldsIt()
        {
            ChemicalHeater heater = Heater(out SubstanceContainer beaker, ("carbon", 5f), ("hydrogen", 5f), ("ethanol", 2.5f), ("oxygen", 2.5f));
            SetTarget(heater, 207);
            Assert.That(heater.Waiting.Recipe.Id, Is.EqualTo("morphine"));
            Assert.That(heater.CatchesFireAtKelvin, Is.GreaterThan(heater.TargetKelvin), "ethanol doesn't light first");
            heater.ServerSwitch(true);

            Run(heater, beaker, 90);

            Assert.That(beaker.GetVolume(Index("morphine")), Is.EqualTo(5f).Within(0.05f));
            Assert.That(heater.Made, Is.EqualTo(Index("morphine")));
            Assert.That(heater.Waiting, Is.Null);

            // In the slot nothing boils off, so the water it leaves stays for the chemist to separate.
            Run(heater, beaker, 300);
            Assert.That(beaker.GetVolume(Index("water")), Is.EqualTo(10f).Within(0.05f));
            Assert.That(beaker.GetVolume(Index("morphine")), Is.EqualTo(5f).Within(0.05f));
            Assert.That(beaker.TemperatureKelvin, Is.EqualTo(480.15f).Within(0.5f));
        }

        [Test]
        public void WithoutPower_OrSwitchedOff_TheBeakerDriftsBackToTheRoom()
        {
            ChemicalHeater heater = Heater(out SubstanceContainer beaker, ("salt", 15f));
            SetTarget(heater, 107);
            heater.ServerSwitch(true);
            Run(heater, beaker, 60);
            float hot = beaker.TemperatureKelvin;
            Assert.That(hot, Is.EqualTo(380.15f).Within(0.5f));

            heater.GetComponent<MachinePowerConsumer>().PowerStatus = PowerStatus.Inactive;
            Run(heater, beaker, 20);
            Assert.That(beaker.TemperatureKelvin, Is.LessThan(hot - 20f));

            heater.GetComponent<MachinePowerConsumer>().PowerStatus = PowerStatus.Powered;
            Run(heater, beaker, 60);
            Assert.That(beaker.TemperatureKelvin, Is.EqualTo(hot).Within(0.5f), "it stayed switched on");
            heater.ServerSwitch(false);
            Run(heater, beaker, 200);
            Assert.That(beaker.TemperatureKelvin, Is.EqualTo(Room).Within(2f));
        }

        [Test]
        public void TheHeater_WarnsOfLeftoverFuel()
        {
            ChemicalHeater heater = Heater(out _, ("oil", 10f), ("welding_fuel", 2f));
            Assert.That(heater.CatchesFireAtKelvin, Is.EqualTo(330f));
            Assert.That(heater.Waiting.Recipe.Id, Is.EqualTo("ash"));
        }

        [Test]
        public void TheHeatItAdds_IsBookedToTheStructure()
        {
            ChemicalHeater heater = Heater(out SubstanceContainer beaker, ("salt", 15f));
            SetTarget(heater, 100);
            heater.ServerSwitch(true);
            double before = _substances.Ledger.AccountJoules(MatterAccount.Structure) + beaker.HeatJoules;
            heater.ServerHeat(5f);
            Assert.That(_substances.Ledger.AccountJoules(MatterAccount.Structure) + beaker.HeatJoules, Is.EqualTo(before).Within(1d));
        }

        [Test]
        public void OxygenStaysInAnOpenBeaker_ButVentsFromAnOpenedCan()
        {
            SubstanceContainer beaker = Vessel(50f, ("oxygen", 20f));
            SubstanceContainer can = Vessel(50f, startsOpen: false, ("oxygen", 20f));
            can.ServerOpen();
            for (int i = 0; i < 100; i++)
            {
                Exchange(beaker);
                Exchange(can);
            }

            Assert.That(beaker.GetVolume(Index("oxygen")), Is.EqualTo(20f).Within(0.01f));
            Assert.That(can.GetVolume(Index("oxygen")), Is.LessThan(20f));
        }

        [TestCase(45f, 10f, 4)]
        [TestCase(15f, 15f, 1)]
        [TestCase(9f, 10f, 0)]
        [TestCase(500f, 5f, 10)]
        public void AsManyFullOnesAsItHolds_UpToTen(float picked, float each, int count) =>
            Assert.That(ChemMasterRules.Count(picked, each), Is.EqualTo(count));

        [Test]
        public void Packing_TakesOnlyWhatIsPicked_AndKeepsTheMatter()
        {
            SubstanceContainer beaker = Vessel(50f, ("morphine", 15f), ("water", 30f));
            SubstanceContainer pill = Vessel(50f);
            var off = new HashSet<ushort> { Index("water") };
            double census = _substances.Ledger.Census(Index("morphine"));
            Assert.That(ChemMasterRules.MainReagent(beaker.Entries, NothingOff), Is.EqualTo(Index("water")));
            Assert.That(ChemMasterRules.MainReagent(beaker.Entries, off), Is.EqualTo(Index("morphine")));

            Assert.That(ChemMasterRules.ServerFill(beaker, off, 10f, pill), Is.True);

            Assert.That(pill.GetVolume(Index("morphine")), Is.EqualTo(10f).Within(0.01f));
            Assert.That(pill.GetVolume(Index("water")), Is.Zero);
            Assert.That(beaker.GetVolume(Index("morphine")), Is.EqualTo(5f).Within(0.01f));
            Assert.That(beaker.GetVolume(Index("water")), Is.EqualTo(30f).Within(0.01f));
            Assert.That(_substances.Ledger.Census(Index("morphine")), Is.EqualTo(census).Within(1e-3));
            Assert.That(ChemMasterRules.ServerFill(beaker, off, 10f, pill), Is.False, "5 mL is no full pill");
            Assert.That(beaker.GetVolume(Index("morphine")), Is.EqualTo(5f).Within(0.01f));
        }

        [Test]
        public void Packing_AMix_KeepsItsShares_ToTheLastDrop()
        {
            SubstanceContainer beaker = Vessel(50f, ("libital", 15f), ("aiuri", 5f));
            SubstanceContainer pill = Vessel(50f);
            Assert.That(ChemMasterRules.ServerFill(beaker, NothingOff, 10f, pill), Is.True);
            Assert.That(pill.GetVolume(Index("libital")), Is.EqualTo(7.5f).Within(0.01f));
            Assert.That(pill.GetVolume(Index("aiuri")), Is.EqualTo(2.5f).Within(0.01f));

            SubstanceContainer second = Vessel(50f);
            Assert.That(ChemMasterRules.ServerFill(beaker, NothingOff, 10f, second), Is.True);
            Assert.That(beaker.CurrentVolumeMl, Is.Zero.Within(0.02f));
        }

        [Test]
        public void APill_GoesDownWhole_OrNotAtAll()
        {
            Pill pill = Pill(("libital", 10f));
            var body = new Stomach { StomachRoomMl = 5f };
            Assert.That(SwallowPillInteraction.ServerSwallow(pill, body), Is.False);
            Assert.That(pill.Dose.CurrentVolumeMl, Is.EqualTo(10f).Within(0.01f));

            body.StomachRoomMl = 100f;
            body.Into = Vessel(100f);
            Assert.That(SwallowPillInteraction.ServerSwallow(pill, body), Is.True);
            Assert.That(pill.Dose.IsEmpty, Is.True);
            Assert.That(body.Into.GetVolume(Index("libital")), Is.EqualTo(10f).Within(0.01f));
        }

        [Test]
        public void APill_DissolvesInLiquid_NotInAnEmptyOrAFullGlass()
        {
            Pill pill = Pill(("libital", 10f));
            Assert.That(DissolvePillInteraction.ServerDissolve(pill, Vessel(50f)), Is.False, "empty");
            Assert.That(DissolvePillInteraction.ServerDissolve(pill, Vessel(50f, ("water", 45f))), Is.False, "full");
            SubstanceContainer glass = Vessel(50f, ("water", 20f));
            Assert.That(DissolvePillInteraction.ServerDissolve(pill, glass), Is.True);
            Assert.That(glass.GetVolume(Index("libital")), Is.EqualTo(10f).Within(0.01f));
        }

        [Test]
        public void ALabel_NamesTheReagentAndTheSize() =>
            Assert.That(ChemLabel.NameFor("Libital", "pill", 10f), Is.EqualTo("Libital pill, 10 mL"));

        private ChemicalHeater Heater(out SubstanceContainer beaker, params (string Id, float Ml)[] mix)
        {
            var go = new GameObject("Heater");
            _objects.Add(go);
            ChemicalHeater heater = go.AddComponent<ChemicalHeater>();
            heater.GetComponent<MachinePowerConsumer>().PowerStatus = PowerStatus.Powered;
            beaker = Vessel(50f, mix);
            beaker.gameObject.AddComponent<InSlot>();
            PrivateFields.Set(heater, "_vessel", beaker);
            return heater;
        }

        private static void SetTarget(ChemicalHeater heater, int celsius)
        {
            for (int i = 0; i < 100 && heater.TargetCelsius != celsius; i++)
            {
                heater.ServerStepTarget(celsius - heater.TargetCelsius);
            }
        }

        // A second at a time: the heater's power tick, then the room's exchange, as the server runs them.
        private void Run(ChemicalHeater heater, SubstanceContainer beaker, int seconds)
        {
            for (int i = 0; i < seconds; i++)
            {
                heater.ServerHeat(1f);
                Exchange(beaker);
            }
        }

        private void Exchange(SubstanceContainer vessel)
        {
            vessel.PostHeat(_substances.Ledger, _air, 1f);
            _substances.Ledger.Exchange();
        }

        private Pill Pill(params (string Id, float Ml)[] dose) => Vessel(50f, dose).gameObject.AddComponent<Pill>();

        private SubstanceContainer Vessel(float capacityMl, params (string Id, float Ml)[] mix) => Vessel(capacityMl, true, mix);

        private SubstanceContainer Vessel(float capacityMl, bool startsOpen, params (string Id, float Ml)[] mix)
        {
            var go = new GameObject("Vessel");
            _objects.Add(go);
            SubstanceContainer container = go.AddComponent<SubstanceContainer>();
            var serialized = new SerializedObject(container);
            serialized.FindProperty("_startsOpen").boolValue = startsOpen;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            container.Init(capacityMl, false);
            _substances.RegisterContainer(container);
            foreach ((string id, float ml) in mix)
            {
                Assert.That(container.Add(MatterAccount.Supply, Index(id), ml, Room), Is.EqualTo(ml).Within(0.01f), id);
            }

            return container;
        }

        private ushort Index(string reagentId) => _substances.Registry.IndexOf(reagentId);

        // Air at room temperature that nothing moves.
        private sealed class StillRoom : ICellAir
        {
            public MatterSite Site { get; set; }

            public bool TryGetAir(Vector3 world, out float kelvin, out float heatCapacity)
            {
                kelvin = Room;
                heatCapacity = 1e6f;
                return true;
            }

            public bool TryGetSite(Vector3 world, out MatterSite site)
            {
                site = Site;
                return true;
            }

            public void ExposeFlame(Vector3 world, float kelvin)
            {
            }
        }

        // A beaker in a machine's slot counts as stowed, as Item says of one in any container.
        private sealed class InSlot : MonoBehaviour, IMatterStowable
        {
            public bool IsStowed => true;
        }

        private sealed class Stomach : IIngestor
        {
            public SubstanceContainer Into { get; set; }

            public bool CanSwallow => true;

            public float StomachRoomMl { get; set; }

            public float ServerIngestFrom(SubstanceContainer vessel, float volumeMl, bool silent = false) => vessel.TransferVolume(Into, volumeMl);
        }
    }
}
