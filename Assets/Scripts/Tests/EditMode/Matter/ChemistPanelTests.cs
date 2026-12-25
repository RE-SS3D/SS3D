using System.Linq;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Substances;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The heater's, the ChemMaster's and the recipe book's panels (UI bible "Chemical heater", "ChemMaster", "Reagent
    /// dispensers"): what crosses the network, and which of the bible's states a snapshot shows.
    /// </summary>
    public sealed class ChemistPanelTests
    {
        [Test]
        public void HeaterSnapshot_RoundTrips()
        {
            ChemicalHeaterInterfaceSnapshot original = Heating();
            original.MachineObjectId = 7;
            original.Made = "Libital";

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteChemicalHeaterInterfaceSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            ChemicalHeaterInterfaceSnapshot read = reader.ReadChemicalHeaterInterfaceSnapshot();

            Assert.AreEqual(7, read.MachineObjectId);
            Assert.AreEqual(MachineInterfaceIds.ChemicalHeater, read.InterfaceId);
            Assert.AreEqual("Chemistry", read.Subtitle);
            Assert.IsTrue(read.On);
            Assert.AreEqual(110, read.TargetCelsius);
            Assert.AreEqual("Antitoxin", read.WaitsFor);
            Assert.AreEqual(380.15f, read.WaitsForKelvin);
            Assert.AreEqual("Libital", read.Made);
            Assert.IsTrue(float.IsPositiveInfinity(read.FireKelvin));
            Assert.AreEqual("beaker", read.Vessel.Name);
            Assert.AreEqual(347.15f, read.Vessel.Kelvin);
            Assert.AreEqual(2, read.Vessel.Contents.Length);
            Assert.AreEqual(0, reader.Remaining);
        }

        [Test]
        public void Heater_Heating_ShowsTheWayToTheTarget()
        {
            ChemicalHeaterInterfaceViewModel model = ChemicalHeaterInterfaceSnapshotMapper.ToViewModel(Heating());

            Assert.AreEqual("Heating", model.StatusHeadline);
            Assert.AreEqual("74 °C", model.Now);
            Assert.AreEqual("Rising", model.NowWords);
            Assert.AreEqual("110 °C", model.Target);
            Assert.Less(model.NowFraction, model.TargetFraction);
            Assert.AreEqual("Antitoxin", model.WaitsFor);
            Assert.AreEqual("from 107 °C", model.WaitsFrom);
            Assert.AreEqual(string.Empty, model.FireWords);
        }

        [Test]
        public void Heater_FireComesBeforeEverythingElse()
        {
            ChemicalHeaterInterfaceSnapshot snapshot = Heating();
            snapshot.FireKelvin = 330.15f;
            snapshot.On = false;

            ChemicalHeaterInterfaceViewModel model = ChemicalHeaterInterfaceSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual("Fire risk", model.StatusHeadline);
            Assert.AreEqual(StatusTone.Danger, model.StatusTone);
            Assert.AreEqual("Catches at 57 °C", model.FireWords);
        }

        [Test]
        public void Heater_OffReactedAndNoVessel()
        {
            ChemicalHeaterInterfaceSnapshot snapshot = Heating();
            snapshot.Made = "Antitoxin";
            Assert.AreEqual("Reacted", ChemicalHeaterInterfaceSnapshotMapper.ToViewModel(snapshot).StatusHeadline);

            snapshot.On = false;
            Assert.AreEqual("Off", ChemicalHeaterInterfaceSnapshotMapper.ToViewModel(snapshot).StatusHeadline);

            snapshot.Vessel = default;
            ChemicalHeaterInterfaceViewModel empty = ChemicalHeaterInterfaceSnapshotMapper.ToViewModel(snapshot);
            Assert.AreEqual("No vessel", empty.StatusHeadline);
            Assert.IsFalse(empty.Vessel.Has);
        }

        [Test]
        public void ChemMasterSnapshot_RoundTrips()
        {
            ChemMasterInterfaceSnapshot original = Pills();
            original.Planned = 4;
            original.Made = 3;

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteChemMasterInterfaceSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            ChemMasterInterfaceSnapshot read = reader.ReadChemMasterInterfaceSnapshot();

            Assert.AreEqual(MachineInterfaceIds.ChemMaster, read.InterfaceId);
            Assert.IsFalse(read.Bottles);
            Assert.AreEqual(1, read.SizeIndex);
            Assert.AreEqual(4, read.Count);
            Assert.AreEqual("Libital", read.Main);
            Assert.AreEqual(45f, read.PickedMl);
            Assert.AreEqual(4, read.Planned);
            Assert.AreEqual(3, read.Made);
            CollectionAssert.AreEqual(original.Reagents, read.Reagents);
            CollectionAssert.AreEqual(original.Picked, read.Picked);
            Assert.AreEqual(0, reader.Remaining);
        }

        [Test]
        public void ChemMaster_SaysWhatItMakesAndWhatStays()
        {
            ChemMasterInterfaceViewModel model = ChemMasterInterfaceSnapshotMapper.ToViewModel(Pills());

            Assert.AreEqual("Ready", model.StatusHeadline);
            Assert.AreEqual("×4", model.Sum);
            Assert.AreEqual("Libital pills, in one pill bottle · 5 mL stays", model.SumWords);
            Assert.AreEqual("Make 4 pills", model.MakeText);
            Assert.IsTrue(model.CanMake);
        }

        [Test]
        public void ChemMaster_MakingNothingPickedAndNoVessel()
        {
            ChemMasterInterfaceSnapshot snapshot = Pills();
            snapshot.Planned = 4;
            snapshot.Made = 3;
            ChemMasterInterfaceViewModel making = ChemMasterInterfaceSnapshotMapper.ToViewModel(snapshot);
            Assert.IsTrue(making.Making);
            Assert.AreEqual("3 of 4", making.StatusWords);

            snapshot = Pills();
            snapshot.Count = 0;
            snapshot.PickedMl = 0f;
            ChemMasterInterfaceViewModel nothing = ChemMasterInterfaceSnapshotMapper.ToViewModel(snapshot);
            Assert.AreEqual("Nothing picked", nothing.StatusHeadline);
            Assert.AreEqual("Switch on what goes in", nothing.SumWords);
            Assert.IsFalse(nothing.CanMake);

            snapshot.Vessel = default;
            Assert.AreEqual("No vessel", ChemMasterInterfaceSnapshotMapper.ToViewModel(snapshot).StatusHeadline);
        }

        [Test]
        public void TheRecipeBook_ListsEveryMedicineAndWhatItIsMadeFrom()
        {
            string path = AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:ReagentRegistry").First());
            var registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(path);

            (DispenserRecipeRow[] medicines, DispenserRecipeRow[] steps) = DispenserRecipeBook.Of(registry);

            TestContext.WriteLine(string.Join("\n", medicines.Concat(steps).Select(row => $"{row.Name} | {row.Does} | {row.Parts} | {row.Heat}")));
            Assert.AreEqual(9, medicines.Length, "eight medicines and LSD");
            Assert.IsNotEmpty(steps);
            Assert.IsTrue(medicines.All(row => row.Does.Length > 0 && row.Parts.Length > 0));
            CollectionAssert.AllItemsAreUnique(medicines.Concat(steps).Select(row => row.Name));
        }

        private static VesselSnapshot Beaker(float kelvin) => new()
        {
            Has = true,
            Name = "beaker",
            CapacityMl = 50f,
            VolumeMl = 50f,
            Kelvin = kelvin,
            Contents = new[]
            {
                new DispenserReagentRow { Name = "Libital", Color = new Color32(200, 80, 80, 255), Ml = 45f },
                new DispenserReagentRow { Name = "Water", Color = new Color32(102, 153, 230, 255), Ml = 5f },
            },
        };

        private static ChemicalHeaterInterfaceSnapshot Heating() => new()
        {
            InterfaceId = MachineInterfaceIds.ChemicalHeater,
            Subtitle = "Chemistry",
            On = true,
            TargetCelsius = 110,
            WaitsFor = "Antitoxin",
            WaitsForKelvin = 380.15f,
            Made = string.Empty,
            FireKelvin = float.PositiveInfinity,
            Vessel = Beaker(347.15f),
        };

        // 45 mL picked at 10 mL each: four pills, 5 mL stays.
        private static ChemMasterInterfaceSnapshot Pills() => new()
        {
            InterfaceId = MachineInterfaceIds.ChemMaster,
            Subtitle = "Chemistry",
            SizeIndex = 1,
            Count = 4,
            Main = "Libital",
            PickedMl = 45f,
            Vessel = Beaker(295.15f),
            Reagents = new ushort[] { 12, 3 },
            Picked = new[] { true, false },
        };
    }
}
