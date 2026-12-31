using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The Animator body's throw twist (<see cref="ThrowTwist"/>), which the game's body and the viewer's twin both run.</summary>
    public class ThrowTwistTests
    {
        private const float Dt = 1f / 60f;
        private const float MaxTwist = 60f;
        private const float SpineShare = 0.4f;

        private static readonly ThrowTwist.Tuning Tuning = new(MaxTwist, SpineShare, 8f, 14f);

        private GameObject _spine;
        private GameObject _chest;
        private ThrowTwist _twist;

        [SetUp]
        public void SetUp()
        {
            _spine = new GameObject("Spine");
            _chest = new GameObject("Chest");
            _twist = new ThrowTwist();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_spine);
            Object.DestroyImmediate(_chest);
        }

        [TestCase(30f, 30f)]
        [TestCase(150f, MaxTwist)]
        [TestCase(210f, -MaxTwist)]
        public void Throwing_ItSettlesOnTheTarget_WithinItsLimit(float targetYaw, float expected)
        {
            Run(targetYaw, true, 2f);

            Assert.AreEqual(expected, _twist.Applied, 0.1f);
            Assert.AreEqual(expected * SpineShare, Mathf.DeltaAngle(0f, _spine.transform.eulerAngles.y), 0.1f);
            Assert.AreEqual(expected * (1f - SpineShare), Mathf.DeltaAngle(0f, _chest.transform.eulerAngles.y), 0.1f);
        }

        [Test]
        public void ThrowOver_ItLetsGo()
        {
            Run(MaxTwist, true, 2f);
            Run(MaxTwist, false, 2f);

            Assert.AreEqual(0f, _twist.Applied);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, _chest.transform.rotation), 0.01f);
        }

        // Each frame the Animator poses the bones afresh, and the twist goes on top.
        private void Run(float targetYaw, bool twisting, float seconds)
        {
            for (float t = 0f; t < seconds; t += Dt)
            {
                _spine.transform.rotation = Quaternion.identity;
                _chest.transform.rotation = Quaternion.identity;
                _twist.Apply(Tuning, _spine.transform, _chest.transform, 0f, targetYaw, twisting, Dt);
            }
        }
    }
}
