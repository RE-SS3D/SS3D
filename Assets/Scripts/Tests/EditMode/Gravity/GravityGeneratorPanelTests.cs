using FishNet.Serializing;
using NUnit.Framework;
using SS3D.UI.MachineInterface;

namespace EditorTests.Gravity
{
    /// <summary>
    /// The gravity generator's panel (the UI bible's "Gravity generator", after /tg/ <c>GravityGenerator.jsx</c>): what
    /// crosses the network and what it says.
    /// </summary>
    public class GravityGeneratorPanelTests
    {
        [Test]
        public void Snapshot_RoundTrips()
        {
            GravityGeneratorInterfaceSnapshot original = new()
            {
                MachineObjectId = 7,
                InterfaceId = MachineInterfaceIds.GravityGenerator,
                Subtitle = "Gravity Generator · Engineering",
                Operational = true,
                Breaker = true,
                On = true,
                ChargingState = GravityGeneratorInterfaceSnapshotMapper.Discharging,
                ChargePercent = 64,
                Powered = true,
            };

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteGravityGeneratorInterfaceSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);

            Assert.That(reader.ReadGravityGeneratorInterfaceSnapshot(), Is.EqualTo(original));
        }

        [Test]
        public void ChargeMode_FollowsTg()
        {
            Assert.That(Map(true, true, GravityGeneratorInterfaceSnapshotMapper.Idle, 100).ChargeModeText, Is.EqualTo("Fully charged"));
            Assert.That(Map(true, true, GravityGeneratorInterfaceSnapshotMapper.Idle, 100).ChargeModeTone, Is.EqualTo(StatusTone.Success));
            Assert.That(Map(false, false, GravityGeneratorInterfaceSnapshotMapper.Idle, 0).ChargeModeText, Is.EqualTo("Not charging"));
            Assert.That(Map(false, false, GravityGeneratorInterfaceSnapshotMapper.Idle, 0).ChargeModeTone, Is.EqualTo(StatusTone.Danger));
            Assert.That(Map(true, false, GravityGeneratorInterfaceSnapshotMapper.Charging, 40).ChargeModeText, Is.EqualTo("Charging"));
            Assert.That(Map(false, true, GravityGeneratorInterfaceSnapshotMapper.Discharging, 40).ChargeModeText, Is.EqualTo("Discharging"));
            Assert.That(Map(false, true, GravityGeneratorInterfaceSnapshotMapper.Discharging, 40).ChargeModeTone, Is.EqualTo(StatusTone.Warning));
        }

        [Test]
        public void ChargeHint_SaysTheTimeToFullOrEmpty()
        {
            // The charge moves 1 % a second either way.
            Assert.That(Map(true, false, GravityGeneratorInterfaceSnapshotMapper.Charging, 46).ChargeHint, Is.EqualTo("Full in 54 s"));
            Assert.That(Map(false, true, GravityGeneratorInterfaceSnapshotMapper.Discharging, 62).ChargeHint, Does.StartWith("Empty in 62 s"));
            Assert.That(Map(false, true, GravityGeneratorInterfaceSnapshotMapper.Discharging, 62).ChargeHint, Does.Contain("breaker"));
            Assert.That(Map(true, true, GravityGeneratorInterfaceSnapshotMapper.Discharging, 18, powered: false).ChargeHint, Does.Contain("APC"));
        }

        [Test]
        public void Chip_SaysWhetherTheStationHasGravity()
        {
            GravityGeneratorInterfaceViewModel running = Map(true, true, GravityGeneratorInterfaceSnapshotMapper.Idle, 100);
            Assert.That(running.StatusHeadline, Is.EqualTo("Gravity on"));
            Assert.That(running.StatusTone, Is.EqualTo(StatusTone.Success));

            GravityGeneratorInterfaceViewModel runningDown = Map(false, true, GravityGeneratorInterfaceSnapshotMapper.Discharging, 62);
            Assert.That(runningDown.StatusHeadline, Is.EqualTo("Gravity on"));
            Assert.That(runningDown.StatusTone, Is.EqualTo(StatusTone.Warning));

            GravityGeneratorInterfaceViewModel spinningUp = Map(true, false, GravityGeneratorInterfaceSnapshotMapper.Charging, 46);
            Assert.That(spinningUp.StatusHeadline, Is.EqualTo("Gravity off"));
            Assert.That(spinningUp.StatusTone, Is.EqualTo(StatusTone.Warning));

            GravityGeneratorInterfaceViewModel off = Map(false, false, GravityGeneratorInterfaceSnapshotMapper.Idle, 0);
            Assert.That(off.StatusHeadline, Is.EqualTo("Gravity off"));
            Assert.That(off.StatusTone, Is.EqualTo(StatusTone.Danger));
        }

        [Test]
        public void RoomPower_ReadsApartFromTheBreaker()
        {
            GravityGeneratorInterfaceViewModel dead = Map(true, true, GravityGeneratorInterfaceSnapshotMapper.Discharging, 18, powered: false);
            Assert.That(dead.RoomPowered, Is.False);
            Assert.That(dead.PowerOn, Is.True);
            Assert.That(dead.RoomPowerText, Does.Contain("APC"));

            GravityGeneratorInterfaceViewModel running = Map(true, true, GravityGeneratorInterfaceSnapshotMapper.Idle, 100);
            Assert.That(running.RoomPowered, Is.True);
            Assert.That(running.RoomPowerText, Does.Contain("3 kW"));
        }

        [TestCase(100, StatusTone.Success)]
        [TestCase(70, StatusTone.Success)]
        [TestCase(69, StatusTone.Warning)]
        [TestCase(30, StatusTone.Warning)]
        [TestCase(29, StatusTone.Danger)]
        [TestCase(0, StatusTone.Danger)]
        public void ChargeBar_GoodAverageBad(int percent, StatusTone tone)
        {
            Assert.That(GravityGeneratorInterfaceSnapshotMapper.ChargeTone(percent), Is.EqualTo(tone));
        }

        [Test]
        public void PowerSwitch_ShowsTheBreaker()
        {
            GravityGeneratorInterfaceViewModel model = Map(false, true, GravityGeneratorInterfaceSnapshotMapper.Discharging, 50);
            Assert.That(model.PowerOn, Is.False);
            Assert.That(model.PowerLocked, Is.False);
            Assert.That(model.ChargePercent, Is.EqualTo(50));
        }

        [Test]
        public void Broken_ShowsNoData_AndLocksThePower()
        {
            GravityGeneratorInterfaceViewModel model = GravityGeneratorInterfaceSnapshotMapper.ToViewModel(new GravityGeneratorInterfaceSnapshot
            {
                Operational = false,
            });
            Assert.That(model.Operational, Is.False);
            Assert.That(model.PowerLocked, Is.True);
            Assert.That(model.ChargeModeText, Is.EqualTo("No data available"));
        }

        private static GravityGeneratorInterfaceViewModel Map(bool breaker, bool on, byte charging, byte charge, bool powered = true) =>
            GravityGeneratorInterfaceSnapshotMapper.ToViewModel(new GravityGeneratorInterfaceSnapshot
            {
                Operational = true,
                Breaker = breaker,
                On = on,
                ChargingState = charging,
                ChargePercent = charge,
                Powered = powered,
            });
    }
}
