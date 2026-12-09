using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Melee reach is measured from the swinging arm's shoulder to the target surface, not to its centre.</summary>
    public class MeleeReachTests
    {
        /// <summary>The hand's reach (<c>Hand._range</c>): melee reads it from the hand, it has no reach of its own.</summary>
        private static readonly RangeLimit HandReach = new(1.5f, 2f);

        private GameObject _target;

        [TearDown]
        public void TearDown()
        {
            if (_target != null)
            {
                Object.DestroyImmediate(_target);
            }
        }

        // The surface counts, so a box whose centre is past the reach (1.45 m to its face, 1.65 m to its middle) is still struck.
        [TestCase(0.9f, true)]
        [TestCase(1.45f, true)]
        [TestCase(1.55f, false)]
        [TestCase(2.0f, false)]
        public void ZoneReach_UsesDistanceToTheColliderSurface(float surfaceDistance, bool expected)
        {
            // 0.4 m box whose near face sits surfaceDistance ahead of the shoulder.
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _target.transform.localScale = Vector3.one * 0.4f;
            _target.transform.position = new Vector3(0f, 1.2f, surfaceDistance + 0.2f);
            Physics.SyncTransforms();

            bool inReach = ZoneTargetResolver.IsMeleeZoneReachInRange(
                new Vector3(0f, 1.2f, 0f), HandReach, _target.GetComponent<Collider>());

            Assert.AreEqual(expected, inReach);
        }
    }
}
