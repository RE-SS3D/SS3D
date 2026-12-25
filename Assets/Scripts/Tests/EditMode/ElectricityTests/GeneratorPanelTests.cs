using FishNet.Serializing;
using NUnit.Framework;
using SS3D.UI.MachineInterface;

namespace EditorTests.ElectricityTests
{
    /// <summary>A fuel generator's panel: what crosses the network and what it says.</summary>
    public class GeneratorPanelTests
    {
        [Test]
        public void Snapshot_RoundTrips()
        {
            GeneratorInterfaceSnapshot original = Base();
            original.MachineObjectId = 7;
            original.InterfaceId = MachineInterfaceIds.Generator;
            original.Subtitle = "Portable Generator · Engineering";
            original.LimiterOff = true;
            original.Heat = 214;

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteGeneratorInterfaceSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);

            Assert.That(reader.ReadGeneratorInterfaceSnapshot(), Is.EqualTo(original));
        }

        [Test]
        public void Running_LocksTheFuelIn_AndShowsTheOutput()
        {
            GeneratorInterfaceSnapshot snapshot = Base();
            GeneratorInterfaceViewModel model = GeneratorInterfaceSnapshotMapper.ToViewModel(snapshot);
            Assert.That(model.CanEject, Is.False);
            Assert.That(model.SwitchLocked, Is.False);
            Assert.That(model.OutputText, Does.StartWith("20 kW"));
            Assert.That(model.TimeLeftText, Is.EqualTo("22 min left"));
            Assert.That(model.StatusHeadline, Is.EqualTo("Running"));

            snapshot.Running = false;
            Assert.That(GeneratorInterfaceSnapshotMapper.ToViewModel(snapshot).CanEject, Is.True);
        }

        [Test]
        public void EmptyOrLoose_CannotBeSwitchedOn_AndSaysWhy()
        {
            GeneratorInterfaceSnapshot empty = Base();
            empty.Running = false;
            empty.Sheets = 0;
            empty.HasFuel = false;
            GeneratorInterfaceViewModel model = GeneratorInterfaceSnapshotMapper.ToViewModel(empty);
            Assert.That(model.SwitchLocked, Is.True);
            Assert.That(model.StatusHeadline, Is.EqualTo("No fuel"));
            Assert.That(model.FuelTone, Is.EqualTo(StatusTone.Danger));

            GeneratorInterfaceSnapshot loose = Base();
            loose.Running = false;
            loose.Bolted = false;
            model = GeneratorInterfaceSnapshotMapper.ToViewModel(loose);
            Assert.That(model.SwitchLocked, Is.True);
            Assert.That(model.StatusHeadline, Is.EqualTo("Loose"));
        }

        [TestCase(0, StatusTone.Success, "Cold")]
        [TestCase(116, StatusTone.Success, "Normal")]
        [TestCase(150, StatusTone.Warning, "Hot")]
        [TestCase(250, StatusTone.Danger, "Overheating")]
        public void Heat_ReadsNormalAtEverySafeLevel(int heat, StatusTone tone, string text)
        {
            GeneratorInterfaceSnapshot snapshot = Base();
            snapshot.Heat = (ushort)heat;
            GeneratorInterfaceViewModel model = GeneratorInterfaceSnapshotMapper.ToViewModel(snapshot);
            Assert.That(model.HeatTone, Is.EqualTo(tone));
            Assert.That(model.HeatText, Is.EqualTo(text));
        }

        private static GeneratorInterfaceSnapshot Base() => new()
        {
            Running = true,
            Bolted = true,
            Sheets = 15,
            HasFuel = true,
            SecondsLeft = 1350,
            Level = 2,
            LevelKw = 10f,
            Heat = 80,
        };
    }
}
