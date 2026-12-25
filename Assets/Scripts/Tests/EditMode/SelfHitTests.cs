using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;

namespace EditorTests
{
    public class SelfHitTests
    {
        [TestCase(BodyZone.Head, HandSide.Right, BodyZone.Head)]
        [TestCase(BodyZone.Groin, HandSide.Left, BodyZone.Groin)]
        [TestCase(BodyZone.LeftArm, HandSide.Right, BodyZone.LeftArm)]
        [TestCase(BodyZone.RightArm, HandSide.Right, BodyZone.Chest)]
        [TestCase(BodyZone.LeftArm, HandSide.Left, BodyZone.Chest)]
        public void Decode_LandsWhereClicked_ButNeverOnTheSwingingArm(BodyZone clicked, HandSide side, BodyZone lands)
        {
            Assert.AreEqual(lands, SelfHit.Decode(SelfHit.Encode(clicked), side));
        }

        [Test]
        public void Decode_ReadsNoneAsASwingAtSomethingElse_AndAnUnknownZoneAsTheChest()
        {
            Assert.IsNull(SelfHit.Decode(SelfHit.None, HandSide.Right));
            Assert.AreEqual(BodyZone.Chest, SelfHit.Decode(byte.MaxValue, HandSide.Right));
        }
    }
}
