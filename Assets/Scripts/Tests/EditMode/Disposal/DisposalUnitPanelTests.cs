using FishNet.Serializing;
using NUnit.Framework;
using SS3D.UI.MachineInterface;

namespace EditorTests.Disposal
{
    /// <summary>The disposal unit's window: what crosses the network, and what it says (design disposal.md §2).</summary>
    public class DisposalUnitPanelTests
    {
        [Test]
        public void Snapshot_RoundTrips()
        {
            DisposalUnitInterfaceSnapshot original = new()
            {
                MachineObjectId = 42,
                InterfaceId = "disposal-unit",
                Subtitle = "Disposal Unit",
                Charging = true,
                HandleDown = true,
                Loaded = true,
                PressurePercent = 37,
            };

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteDisposalUnitInterfaceSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);

            Assert.That(reader.ReadDisposalUnitInterfaceSnapshot(), Is.EqualTo(original));
        }

        [Test]
        public void Mapper_ShowsWhatTheUnitIsDoing()
        {
            DisposalUnitInterfaceViewModel off = Map(new DisposalUnitInterfaceSnapshot());
            DisposalUnitInterfaceViewModel charging = Map(new DisposalUnitInterfaceSnapshot { Charging = true, PressurePercent = 40 });
            DisposalUnitInterfaceViewModel ready = Map(new DisposalUnitInterfaceSnapshot { Full = true, Loaded = true });
            DisposalUnitInterfaceViewModel flushing = Map(new DisposalUnitInterfaceSnapshot { Full = true, Flushing = true });

            Assert.That(off.StatusBadgeText, Is.EqualTo("OFF"));
            Assert.That(off.ContentsText, Is.EqualTo("Nothing inside"));
            Assert.That(charging.StatusBadgeText, Is.EqualTo("PRESSURIZING"));
            Assert.That(charging.PumpOn, Is.True);
            Assert.That(charging.PressurePercent, Is.EqualTo(40));
            Assert.That(ready.StatusBadgeText, Is.EqualTo("READY"));
            Assert.That(ready.PumpLocked, Is.True);
            Assert.That(ready.HandleLocked, Is.False);
            Assert.That(ready.ContentsText, Is.EqualTo("Something inside"));
            Assert.That(flushing.StatusBadgeText, Is.EqualTo("FLUSHING"));
            Assert.That(flushing.HandleLocked, Is.True);
        }

        private static DisposalUnitInterfaceViewModel Map(DisposalUnitInterfaceSnapshot snapshot) =>
            DisposalUnitInterfaceSnapshotMapper.ToViewModel(snapshot);
    }
}
