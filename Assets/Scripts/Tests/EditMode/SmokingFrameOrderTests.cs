using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Smoking;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// What smoke and flame hang on is posed late in the frame: until the procedural body has run, the hand and the head are where
    /// the Animator underneath has them. Read before that, the smoke rises beside the cigar (smoking.md §6).
    /// </summary>
    public sealed class SmokingFrameOrderTests
    {
        [Test]
        public void SmokeAndFlame_ReadTheTip_AfterTheBodyHoldsIt()
        {
            int held = OrderOf<HeldItemFlyIn>();

            Assert.Greater(OrderOf<SmokableVisuals>(), held);
            Assert.Greater(OrderOf<LighterVisuals>(), held);
            Assert.Greater(OrderOf<SmokeCloud>(), OrderOf<SmokableVisuals>(), "The cloud steps with this frame's tip");
        }

        private static int OrderOf<T>() =>
            System.Attribute.GetCustomAttribute(typeof(T), typeof(DefaultExecutionOrder)) is DefaultExecutionOrder order ? order.order : 0;
    }
}
