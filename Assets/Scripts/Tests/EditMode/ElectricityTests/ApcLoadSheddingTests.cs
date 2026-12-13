using NUnit.Framework;
using SS3D.Systems.Electricity;

namespace EditorTests
{
    /// <summary>A low cell cuts an APC's channels as /tg/'s does (electricity.md §4).</summary>
    public class ApcLoadSheddingTests
    {
        private const ApcControlFlags LightsAndEquipment = ApcControlFlags.Lighting | ApcControlFlags.Equipment;

        [TestCase(1f, ApcControlFlags.None)]
        [TestCase(0.3f, ApcControlFlags.None)]
        [TestCase(0.29f, ApcControlFlags.Equipment)]
        [TestCase(0.15f, ApcControlFlags.Equipment)]
        [TestCase(0.14f, LightsAndEquipment)]
        [TestCase(0.01f, LightsAndEquipment)]
        [TestCase(0f, ApcControlFlags.All)]
        public void EquipmentGoesBelow30_LightsBelow15_AndAllWhenEmpty(float charge, ApcControlFlags cut)
        {
            Assert.AreEqual(cut, ApcLoadShedding.Shed(charge, ApcControlFlags.None));
        }

        [TestCase(0.34f, ApcControlFlags.Equipment, ApcControlFlags.Equipment)]
        [TestCase(0.35f, ApcControlFlags.Equipment, ApcControlFlags.None)]
        [TestCase(0.19f, LightsAndEquipment, LightsAndEquipment)]
        [TestCase(0.21f, LightsAndEquipment, ApcControlFlags.Equipment)]
        [TestCase(0.04f, ApcControlFlags.All, ApcControlFlags.All)]
        [TestCase(0.06f, ApcControlFlags.All, LightsAndEquipment)]
        public void ACutChannelComesBackALittlePastItsThreshold(float charge, ApcControlFlags cut, ApcControlFlags next)
        {
            Assert.AreEqual(next, ApcLoadShedding.Shed(charge, cut));
        }
    }
}
