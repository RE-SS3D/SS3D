using NUnit.Framework;
using SS3D.Systems.Entities.Dragging;
using UnityEngine;

namespace EditorTests
{
    // Guards: what is dragged follows the way its dragger walked: straight to them in the open, else by the latest point of
    // their walk it can reach, on to the next once there, with the rope's length measured along that way · Not cheaper
    // because: already the cheapest tier (pure logic)
    public class DragTrailTests
    {
        private static readonly Vector3 Corner = new(0f, 0f, 2f);
        private static readonly Vector3 End = new(2f, 0f, 2f);

        private DragTrail _trail;

        [SetUp]
        public void WalkRoundACorner()
        {
            _trail = new DragTrail();
            _trail.Begin(Vector3.zero, Vector3.zero);
            for (int step = 1; step <= 40; step++)
                _trail.Watch(step <= 20 ? new Vector3(0f, 0f, step * 0.1f) : new Vector3((step - 20) * 0.1f, 0f, 2f));
        }

        [Test]
        public void InTheOpen_ItHeadsStraightForTheDragger()
        {
            Assert.AreEqual(End, _trail.Next(Vector3.zero, End, _ => true, out float length));
            Assert.AreEqual(Mathf.Sqrt(8f), length, 1e-3f);
        }

        [Test]
        public void RoundACorner_ItHeadsForTheLatestPointInReach_AndTheRopeGoesThatWay()
        {
            Vector3 next = _trail.Next(Vector3.zero, End, point => point.x < 0.3f, out float length);
            Assert.AreEqual(0f, Vector3.Distance(next, Corner), 0.31f, "the corner they walked round");
            Assert.AreEqual(Vector3.Distance(Vector3.zero, next) + Vector3.Distance(next, End), length, 0.01f, "to that point and on to the dragger");
        }

        [Test]
        public void AtAPoint_ItGoesOnToTheNext()
        {
            Vector3 next = _trail.Next(Corner, End, _ => false, out float length);
            Assert.Greater(next.x, 0.05f, "on along the walk");
            Assert.AreEqual(2f, length, 0.25f);
        }

        [Test]
        public void ADraggerPutElsewhere_LeavesNoWayBehind()
        {
            var far = new Vector3(9f, 0f, 9f);
            _trail.Watch(far);
            Assert.AreEqual(far, _trail.Next(Vector3.zero, far, point => point.x < 5f, out _), "their old walk leads nowhere");
        }
    }
}
