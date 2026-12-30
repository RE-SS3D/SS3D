using System;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Evacuation;
using SS3D.Tests;
using SS3D.UI.MachineInterface;
using SS3D.UI.MainHud.Components;

namespace EditorTests
{
    /// <summary>
    /// What the communications console and the countdown chip tell the crew (round-end.md §3): the snapshot round trip, and
    /// what can be asked for in each phase.
    /// </summary>
    public class CommsConsoleTests : EditModeTest
    {
        private static CommsConsoleSnapshot Snapshot(EvacPhase phase, EvacRefusal call, EvacRefusal recall) => new()
        {
            MachineObjectId = 42,
            InterfaceId = MachineInterfaceIds.CommsConsole,
            ModelLabel = "NT-COM",
            LocationLabel = "Bridge",
            Powered = true,
            Phase = (byte)phase,
            SecondsLeft = 125,
            DockName = "Arrivals",
            CallRefusal = (byte)call,
            RecallRefusal = (byte)recall,
            RefusalText = string.Empty,
        };

        [Test]
        public void Serializer_RoundTrips()
        {
            CommsConsoleSnapshot original = Snapshot(EvacPhase.Called, EvacRefusal.AlreadyCalled, EvacRefusal.RecallLocked);
            original.RecallLocked = true;
            original.RefusalSequence = 3;
            original.RefusalText = CommsConsoleController.NeedsCommand;

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteCommsConsoleSnapshot(original);
            ArraySegment<byte> segment = writer.GetArraySegment();
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            CommsConsoleSnapshot copy = reader.ReadCommsConsoleSnapshot();
            Assert.AreEqual(0, reader.Remaining);
            reader.Store();
            writer.Store();
            Assert.AreEqual(original, copy);
        }

        [Test]
        public void Idle_TakesACall()
        {
            CommsConsoleViewModel model = CommsConsoleSnapshotMapper.ToViewModel(
                Snapshot(EvacPhase.Idle, EvacRefusal.None, EvacRefusal.NothingToRecall));
            Assert.IsTrue(model.CanCall);
            Assert.IsFalse(model.CanRecall);
            Assert.IsEmpty(model.WhyNot);
        }

        [Test]
        public void Idle_SaysWhyNoCallIsTaken()
        {
            CommsConsoleViewModel model = CommsConsoleSnapshotMapper.ToViewModel(
                Snapshot(EvacPhase.Idle, EvacRefusal.TooEarly, EvacRefusal.NothingToRecall));
            Assert.IsFalse(model.CanCall);
            Assert.AreEqual(EvacText.Refusal(EvacRefusal.TooEarly), model.WhyNot);
        }

        [Test]
        public void Called_CountsDownAndTakesARecall()
        {
            CommsConsoleViewModel model = CommsConsoleSnapshotMapper.ToViewModel(
                Snapshot(EvacPhase.Called, EvacRefusal.AlreadyCalled, EvacRefusal.None));
            Assert.IsTrue(model.CanRecall);
            Assert.IsFalse(model.CanCall);
            Assert.AreEqual("2:05", model.Badge);
            StringAssert.Contains("Arrivals", model.Explanation);
        }

        [Test]
        public void AutomaticCall_SaysItCannotBeRecalled()
        {
            CommsConsoleSnapshot snapshot = Snapshot(EvacPhase.Called, EvacRefusal.AlreadyCalled, EvacRefusal.RecallLocked);
            snapshot.RecallLocked = true;
            CommsConsoleViewModel model = CommsConsoleSnapshotMapper.ToViewModel(snapshot);
            Assert.IsFalse(model.CanRecall);
            StringAssert.Contains("can't be recalled", model.Explanation);
        }

        [Test]
        public void WithoutPower_NothingCanBeAskedFor()
        {
            CommsConsoleSnapshot snapshot = Snapshot(EvacPhase.Idle, EvacRefusal.None, EvacRefusal.None);
            snapshot.Powered = false;
            CommsConsoleViewModel model = CommsConsoleSnapshotMapper.ToViewModel(snapshot);
            Assert.IsFalse(model.CanCall || model.CanRecall);
        }

        [TestCase(EvacPhase.Idle, "")]
        [TestCase(EvacPhase.Called, "Shuttle in 1:05")]
        [TestCase(EvacPhase.Docked, "Leaves in 1:05")]
        [TestCase(EvacPhase.InTransit, "CentCom in 1:05")]
        [TestCase(EvacPhase.Arrived, "")]
        [TestCase(EvacPhase.Returning, "")]
        public void Chip_ShowsACountdownWhileOneMatters(EvacPhase phase, string expected) =>
            Assert.AreEqual(expected, EvacChip.Text(phase, 65));
    }
}
