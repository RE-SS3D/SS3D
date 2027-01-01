using NUnit.Framework;
using SS3D.Systems.Combat;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Which throws a body can catch (combat.md §3), and what throw mode tells the server.</summary>
    public class ThrownCatchTests
    {
        [TestCase(0f, true, TestName = "Straight at the face")]
        [TestCase(90f, true, TestName = "From the side")]
        [TestCase(-90f, true, TestName = "From the other side")]
        [TestCase(150f, false, TestName = "From behind a shoulder")]
        [TestCase(180f, false, TestName = "In the back")]
        public void AnItem_IsCaught_FromAnywhereButBehind(float comesFrom, bool caught)
        {
            Vector3 from = Quaternion.Euler(0f, comesFrom, 0f) * Vector3.forward;
            Assert.AreEqual(caught, ThrownCatch.ComesFromAhead(Vector3.forward, (-from * 7f) + (Vector3.down * 2f)));
        }

        [Test]
        public void AnItemFallingStraightDown_CanBeCaught()
        {
            Assert.IsTrue(ThrownCatch.ComesFromAhead(Vector3.forward, Vector3.down * 5f));
        }

        // The owner only tells the server when this changes.
        [Test]
        public void TheReadyState_SeesEveryFieldChange()
        {
            ThrowReadyState ready = new() { Active = true, Variant = 1, Reach = 17 };
            Assert.IsTrue(ready.Equals(new ThrowReadyState { Active = true, Variant = 1, Reach = 17 }));
            Assert.IsFalse(ready.Equals(new ThrowReadyState { Active = true, Variant = 2, Reach = 17 }));
            Assert.IsFalse(ready.Equals(new ThrowReadyState { Active = true, Variant = 1, Reach = 34 }));
            Assert.IsFalse(ThrowReadyState.ToCatch.Equals(default));
        }
    }
}
