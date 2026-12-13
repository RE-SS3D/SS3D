using NUnit.Framework;
using SS3D.Systems.Electricity;

namespace EditorTests
{
    /// <summary>The APC's three channel switches: Off, On, Auto (electricity.md §4).</summary>
    public class ApcBreakersTests
    {
        private const ApcControlFlags LowCell = ApcControlFlags.Lighting | ApcControlFlags.Equipment;

        [Test]
        public void Auto_FeedsEveryChannel_UntilALowCellCutsIt()
        {
            ApcBreakers breakers = ApcBreakers.AllAuto;

            Assert.AreEqual(ApcControlFlags.All, breakers.Feeding(ApcControlFlags.None));
            Assert.AreEqual(ApcControlFlags.Environment, breakers.Feeding(LowCell));
        }

        [Test]
        public void On_OutlastsALowCell_AndOffIsNeverFed()
        {
            ApcBreakers breakers = ApcBreakers.AllAuto
                .With(ApcControlFlags.Equipment, ApcChannelSetting.On)
                .With(ApcControlFlags.Environment, ApcChannelSetting.Off);

            Assert.AreEqual(ApcControlFlags.Equipment, breakers.Feeding(LowCell));
            Assert.AreEqual(ApcControlFlags.Lighting | ApcControlFlags.Equipment, breakers.Feeding(ApcControlFlags.None));
        }

        [Test]
        public void AChannelGoesBetweenAllThreeSettings()
        {
            ApcBreakers breakers = ApcBreakers.AllAuto;
            foreach (ApcChannelSetting setting in new[] { ApcChannelSetting.On, ApcChannelSetting.Off, ApcChannelSetting.Auto })
            {
                breakers = breakers.With(ApcControlFlags.Lighting, setting);

                Assert.AreEqual(setting, breakers.SettingOf(ApcControlFlags.Lighting));
                Assert.AreEqual(ApcChannelSetting.Auto, breakers.SettingOf(ApcControlFlags.Equipment), "the others stay");
            }
        }

        [Test]
        public void AnEmptyCell_TurnsOnToOff_AndLeavesAutoOnAuto()
        {
            ApcBreakers breakers = ApcBreakers.AllAuto.With(ApcControlFlags.Equipment, ApcChannelSetting.On).WithForcedOff();

            Assert.AreEqual(ApcChannelSetting.Off, breakers.SettingOf(ApcControlFlags.Equipment));
            Assert.AreEqual(ApcChannelSetting.Auto, breakers.SettingOf(ApcControlFlags.Lighting));
        }
    }
}
