using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Data.Generated;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Inventory.Items;
using SS3D.Tests;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Components;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>What the handheld gas analyzer says about a gas (atmospherics.md §4), and that its item can say it.</summary>
    public class GasAnalyzerTests : EditModeTest
    {
        private const string PrefabPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Engineering/GasAnalyzer.prefab";

        [Test]
        public void Snapshot_RoundTrips()
        {
            GasAnalyzerInterfaceSnapshot original = Reading(GasAnalyzerSubjectKind.Tank, 101.3f, 293f, 0.2f, 0.8f, 0f, 0f);

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteGasAnalyzerInterfaceSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            GasAnalyzerInterfaceSnapshot read = reader.ReadGasAnalyzerInterfaceSnapshot();

            Assert.AreEqual(original.MachineObjectId, read.MachineObjectId);
            Assert.AreEqual(original.InterfaceId, read.InterfaceId);
            Assert.AreEqual(original.Kind, read.Kind);
            Assert.AreEqual(original.Subject, read.Subject);
            Assert.IsTrue(read.Live);
            Assert.AreEqual(original.TemperatureKelvin, read.TemperatureKelvin);
            Assert.AreEqual(original.Moles, read.Moles);
            Assert.AreEqual(original.VolumeLitres, read.VolumeLitres);
            Assert.AreEqual(original.Gases.Length, read.Gases.Length);
            Assert.AreEqual(original.Reading.PressureKpa, read.Reading.PressureKpa);
            Assert.That(read.Reading.Fractions[1], Is.EqualTo(0.8f));
            Assert.AreEqual(0, reader.Remaining, "everything written is read");

            reader.Store();
            writer.Store();
        }

        // A joined player reads what was sent: rounded shares once lost plasma just past the air alarm's 0.1%.
        [Test]
        public void TracePlasma_IsUnsafe_OnAJoinedClientToo()
        {
            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteGasAnalyzerInterfaceSnapshot(Reading(GasAnalyzerSubjectKind.Air, 101.3f, 293f, 0.2f, 0.7985f, 0f, 0.0015f));
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            GasAnalyzerInterfaceViewModel model = GasAnalyzerInterfaceSnapshotMapper.ToViewModel(reader.ReadGasAnalyzerInterfaceSnapshot());

            Assert.AreEqual("UNSAFE", model.StatusBadgeText);
            Assert.AreEqual("Plasma", model.StatusSubline);
            Assert.AreEqual(3, model.Gases.Count, "and the plasma is listed");

            reader.Store();
            writer.Store();
        }

        [TestCase(101.3f, 293f, 0.2f, 0.8f, 0f, "SAFE", "Within station limits")]
        [TestCase(101.3f, 293f, 0.2f, 0.7f, 0.1f, "UNSAFE", "Plasma")]
        [TestCase(101.3f, 293f, 0f, 1f, 0f, "UNSAFE", "Low oxygen")]
        [TestCase(30f, 293f, 0.2f, 0.8f, 0f, "UNSAFE", "Low pressure")]
        [TestCase(101.3f, 600f, 0.2f, 0.8f, 0f, "UNSAFE", "Too hot")]
        [TestCase(0f, 293f, 0f, 0f, 0f, "VACUUM", "Suit and internals only")]
        public void Air_IsJudgedByTheAirAlarmsLimits(float kpa, float kelvin, float oxygen, float nitrogen, float plasma, string badge, string advice)
        {
            GasAnalyzerInterfaceViewModel model = GasAnalyzerInterfaceSnapshotMapper.ToViewModel(
                Reading(GasAnalyzerSubjectKind.Air, kpa, kelvin, oxygen, nitrogen, 0f, plasma));

            Assert.AreEqual(badge, model.StatusBadgeText);
            Assert.AreEqual(advice, model.StatusSubline);
        }

        [TestCase(1f, 0f, 0f, "GAS", "Oxygen", "Nothing else in it")]
        [TestCase(0f, 0.995f, 0.005f, "GAS", "Nitrogen", "Traces of plasma")]
        [TestCase(0.2f, 0.8f, 0f, "GAS", "Mixed gas", "Mostly nitrogen")]
        [TestCase(0f, 0f, 1f, "TOXIC", "Plasma", "Toxic: holds plasma")]
        [TestCase(0f, 0f, 0f, "EMPTY", "Empty", "Nothing in it to speak of")]
        public void AContainersGas_IsNamed_NotJudgedAsAir(float oxygen, float nitrogen, float plasma, string badge, string headline, string subline)
        {
            GasAnalyzerInterfaceViewModel model = GasAnalyzerInterfaceSnapshotMapper.ToViewModel(
                Reading(GasAnalyzerSubjectKind.Canister, 4500f, 293f, oxygen, nitrogen, 0f, plasma));

            Assert.AreEqual(badge, model.StatusBadgeText);
            Assert.AreEqual(headline, model.StatusHeadline);
            Assert.AreEqual(subline, model.StatusSubline);
        }

        [Test]
        public void Gases_AreListedMostFirst_WithoutTheMissingOnes()
        {
            GasAnalyzerInterfaceViewModel model = GasAnalyzerInterfaceSnapshotMapper.ToViewModel(
                Reading(GasAnalyzerSubjectKind.Air, 100f, 293.15f, 0.2f, 0.8f, 0f, 0f));

            Assert.AreEqual(2, model.Gases.Count);
            Assert.AreEqual("N2", model.Gases[0].Symbol);
            Assert.AreEqual("80.0%", model.Gases[0].PercentText);
            Assert.AreEqual("80.0 kPa", model.Gases[0].PressureText);
            Assert.AreEqual("100.0", model.PressureText);
            Assert.AreEqual("20.0 °C · 293 K", model.TemperatureText);
            Assert.AreEqual("104 mol in 2500 L", model.AmountText);
        }

        [Test]
        public void Prefab_IsASmallTool_WithTheAnalyzerAndNotTheHealthScanner()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab.GetComponent<GasAnalyzerInterfaceController>());
            Assert.IsNull(prefab.GetComponent<HealthScannerInterfaceController>(), "copied from the scanner, but must not scan people");
            Item item = prefab.GetComponent<Item>();
            Assert.AreEqual(Items.GasAnalyzer, item.Asset.Id);
            Assert.AreEqual(SizeClass.Small, item.SizeClass);
        }

        private static GasAnalyzerInterfaceSnapshot Reading(GasAnalyzerSubjectKind kind, float kpa, float kelvin, params float[] fractions)
        {
            float total = 0f;
            foreach (float fraction in fractions)
                total += fraction;

            var snapshot = new GasAnalyzerInterfaceSnapshot
            {
                MachineObjectId = 7,
                InterfaceId = MachineInterfaceIds.GasAnalyzer,
                Kind = kind,
                Subject = "Subject",
                Live = true,
                TemperatureKelvin = kelvin,
                Moles = total > 0f ? 104f : 0f,
                VolumeLitres = 2500f,
                Gases = FilterInterfaceViewModel.PreviewGases(),
                Reading = new GasLineReading { PressureKpa = total > 0f ? kpa : 0f, Fractions = fractions },
            };
            snapshot.Hazards = kind == GasAnalyzerSubjectKind.Air ? GasAnalyzerSubject.Judge(snapshot) : AirAlarmState.None;
            return snapshot;
        }
    }
}
