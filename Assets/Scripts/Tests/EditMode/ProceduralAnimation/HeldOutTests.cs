using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    /// <summary>What is held out to someone: an injector's tip points at the spot it goes into (chemistry §9).</summary>
    public class HeldOutTests
    {
        [Test]
        public void TheTip_PointsAtTheSpot_AndTheFistStaysWhereItWas()
        {
            Transform upper = new GameObject("Upper").transform;
            Transform lower = Child(upper, new Vector3(0f, -0.28f, 0.02f));
            Transform hand = Child(lower, new Vector3(0f, 0f, 0.26f));
            Transform fist = Child(hand, new Vector3(0f, 0f, 0.08f));
            Transform item = Child(fist, Vector3.zero);
            item.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            try
            {
                Vector3 tip = new(0f, 0f, 0.138f);
                Vector3 spot = fist.position + (new Vector3(0.2f, -0.1f, 0.97f).normalized * tip.z);
                Vector3 before = fist.position;
                TwoBoneChain arm = new(upper, lower, hand, Vector3.forward);

                HeldTip.Point(arm, fist, item, tip, spot, 0f);
                Assert.Greater(Vector3.Distance(item.TransformPoint(tip), spot), 0.1f, "not without weight");

                HeldTip.Point(arm, fist, item, tip, spot, 1f);
                Assert.Less(Vector3.Distance(item.TransformPoint(tip), spot), 0.01f, "the tip isn't on the spot");
                Assert.Less(Vector3.Distance(fist.position, before), 0.005f, "the fist moved");
            }
            finally
            {
                Object.DestroyImmediate(upper.gameObject);
            }
        }

        private static Transform Child(Transform parent, Vector3 at)
        {
            Transform child = new GameObject("Bone").transform;
            child.SetParent(parent, false);
            child.localPosition = at;
            return child;
        }
    }
}
