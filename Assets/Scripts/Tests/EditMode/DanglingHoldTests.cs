using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// What hangs on a <see cref="DanglingHold"/> (the PDA or card on the right hip) hangs still while the body stands, trails
    /// behind a walk, never swings further than its limit or in through the body, settles again, and starts hanging after a
    /// teleport. The tests step <see cref="DanglingHold.Swing"/> as the frames would, at 60 per second.
    /// </summary>
    public class DanglingHoldTests
    {
        private const float Frame = 1f / 60f;
        /// <summary>The component's defaults: 45 degrees out, 3 in.</summary>
        private const float MaxSwing = 45f;
        private const float MaxInward = 3f;

        private GameObject _body;
        private Transform _item;
        private DanglingHold _hold;

        [SetUp]
        public void SetUp()
        {
            _body = new GameObject("body") { hideFlags = HideFlags.DontSave };
            Transform point = new GameObject("hold").transform;
            point.SetParent(_body.transform, false);
            point.localPosition = new Vector3(0.16f, 0.07f, 0f);
            _item = new GameObject("item").transform;
            _item.SetParent(point, false);
            _hold = point.gameObject.AddComponent<DanglingHold>();
            typeof(DanglingHold).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_hold, null);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_body);

        /// <summary>Degrees the hold is turned from hanging with the body.</summary>
        private float Swung() => Quaternion.Angle(_hold.transform.rotation, _body.transform.rotation);

        /// <summary>Which way the hanging weight points, in the body's space: x out of the body, z forward.</summary>
        private Vector3 Hanging() => _body.transform.InverseTransformDirection(_hold.transform.rotation * Vector3.down);

        /// <summary>Walks the body at <paramref name="velocity"/> for <paramref name="seconds"/>; returns the most it swung.</summary>
        private float Walk(Vector3 velocity, float seconds)
        {
            float most = 0f;
            for (float t = 0f; t < seconds; t += Frame)
            {
                _body.transform.position += velocity * Frame;
                _hold.Swing(Frame);
                most = Mathf.Max(most, Swung());
            }

            return most;
        }

        [TestCase(0f)]
        [TestCase(90f)]
        public void StandingStill_HangsWithTheBody(float yaw)
        {
            _body.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Walk(Vector3.zero, 1f);
            Assert.Less(Swung(), 0.5f, "hangs straight down from the hip");
        }

        [Test]
        public void StartingToWalk_TrailsBehind()
        {
            float most = Walk(Vector3.forward * 3f, 0.25f);
            Assert.Greater(most, 5f, "swings back as the body sets off");
            Assert.Less(Hanging().z, -0.05f, "and the weight is behind the point");
        }

        [Test]
        public void ARush_NeverSwingsPastItsLimit()
        {
            // Out to the right, away from the body: the whole swing is allowed, and no more.
            float most = Walk(Vector3.left * 25f, 0.5f);
            Assert.Greater(most, MaxSwing - 5f, "a rush swings it right out");
            Assert.LessOrEqual(most, MaxSwing + 0.5f, "but no further than its limit");
        }

        [Test]
        public void ABodyMovingIntoIt_KnocksAgainstTheBody()
        {
            // The body moves toward the item's side, so the weight lags in toward the body.
            float inwardLimit = Mathf.Sin(MaxInward * Mathf.Deg2Rad) + 0.01f;
            for (float t = 0f; t < 0.5f; t += Frame)
            {
                _body.transform.position += Vector3.right * (4f * Frame);
                _hold.Swing(Frame);
                Assert.GreaterOrEqual(Hanging().x, -inwardLimit, "it never swings in through the body");
            }
        }

        [Test]
        public void AfterTheBodyStops_SettlesHanging()
        {
            Walk(Vector3.forward * 4f, 0.5f);
            Walk(Vector3.zero, 4f);
            Assert.Less(Swung(), 2f, "the swing has died away");
        }

        [Test]
        public void ATeleport_StartsHangingAtTheNewPlace()
        {
            Walk(Vector3.forward * 4f, 0.3f);
            _body.transform.position += new Vector3(0f, 0f, 50f);
            _hold.Swing(Frame);
            Assert.Less(Swung(), 0.5f, "a jump is not a swing");
        }

        [Test]
        public void WithNothingHanging_RestsAtItsOwnRotation()
        {
            Walk(Vector3.forward * 4f, 0.25f);
            Assert.Greater(Swung(), 1f, "swinging while something hangs");

            Object.DestroyImmediate(_item.gameObject);
            _hold.Swing(Frame);
            Assert.Less(Quaternion.Angle(_hold.transform.localRotation, Quaternion.identity), 0.01f, "back at its rest");
        }
    }
}
