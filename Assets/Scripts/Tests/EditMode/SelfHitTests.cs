using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using System.Collections.Generic;
using UnityEngine;

namespace EditorTests
{
    public class SelfHitTests
    {
        // Far from anything else an EditMode scene may hold.
        private static readonly Vector3 Here = new(0f, 6000f, 0f);

        private readonly List<GameObject> _made = new();

        [TearDown]
        public void TearDown()
        {
            _made.ForEach(Object.DestroyImmediate);
            _made.Clear();
        }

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

        [TestCase(3f)]
        [TestCase(12f)]
        public void TryResolve_FindsOnesOwnBodyAtAnyZoom(float cameraDistance)
        {
            HumanHealthController self = Body(0f);

            Assert.IsTrue(Resolves(self, cameraDistance));
        }

        [Test]
        public void TryResolve_LeavesOneselfOut_BehindSomethingSolid()
        {
            HumanHealthController self = Body(0f);
            Box(-1f);

            Assert.IsFalse(Resolves(self, 12f));
        }

        [TestCase(-1f)]
        [TestCase(1f)]
        public void TryResolve_LeavesOneselfOut_WithSomeoneElseUnderTheCursor(float theirPlace)
        {
            HumanHealthController self = Body(0f);
            Body(theirPlace);

            Assert.IsFalse(Resolves(self, 12f));
        }

        [Test]
        public void TryResolve_FindsOneself_WithSomeoneBehindAWallBehind()
        {
            HumanHealthController self = Body(0f);
            Box(1f);
            Body(2f);

            Assert.IsTrue(Resolves(self, 12f));
        }

        private static bool Resolves(HumanHealthController self, float cameraDistance)
        {
            Physics.SyncTransforms();
            return SelfHit.TryResolve(new Ray(Here + (Vector3.back * cameraDistance), Vector3.forward), self, out _, out _);
        }

        private HumanHealthController Body(float along)
        {
            GameObject body = Box(along);
            body.layer = LayerMask.NameToLayer("Characters");
            body.AddComponent<ZoneTargetCollider>();
            return body.AddComponent<HumanHealthController>();
        }

        private GameObject Box(float along)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.localScale = Vector3.one * 0.4f;
            box.transform.position = Here + (Vector3.forward * along);
            _made.Add(box);
            return box;
        }
    }
}
