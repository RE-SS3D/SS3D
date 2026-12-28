using NUnit.Framework;
using SS3D.UI.MachineInterface;

namespace EditorTests
{
    public class VentInterfaceSnapshotMapperTests
    {
        [Test]
        public void IdleVent_ShowsTheRoomItStandsIn_NotMockupPressures()
        {
            VentInterfaceViewModel model = VentInterfaceSnapshotMapper.ToViewModel(new VentInterfaceSnapshot
            {
                Scenario = (byte)VentScenario.Idle,
                Powered = true,
                TargetPressureKpa = 101,
                RoomPressureKpa = 0.7f,
                LinePressureKpa = 258f,
            });

            Assert.AreEqual("0.7 kPa", model.ExternalPressureText);
            Assert.AreEqual("258.0 kPa", model.InternalPressureText);
            Assert.AreEqual(StatusTone.Warning, model.ExternalTone);
            Assert.AreNotEqual("Pressure equalized.", model.StatusSubline);
        }

        [TestCase(false, "Pressure equalized.")]
        [TestCase(true, "Pressure equalized. The fan still wears.")]
        public void VentAtItsTarget_SaysWhenItsFanWearsForNothing(bool overclocked, string expected)
        {
            VentInterfaceViewModel model = VentInterfaceSnapshotMapper.ToViewModel(new VentInterfaceSnapshot
            {
                Scenario = (byte)VentScenario.Idle,
                PowerOk = true,
                Powered = true,
                Connected = true,
                ChecksRoom = true,
                TargetPressureKpa = 101,
                RoomPressureKpa = 101f,
                LinePressureKpa = 258f,
                Overclocked = overclocked,
            });

            Assert.AreEqual(expected, model.StatusSubline);
        }
    }
}
