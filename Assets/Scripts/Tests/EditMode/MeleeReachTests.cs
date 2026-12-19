using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.Combat;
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

        // A dual-grid wall is a non-convex mesh collider with no nearest point: a swing from 6 m must not read as touching it.
        [Test]
        public void StructuralReach_ToANonConvexMeshWall_IsItsDistance_NotZero()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(_target.GetComponent<Collider>());
            MeshCollider wall = _target.AddComponent<MeshCollider>();
            wall.sharedMesh = _target.GetComponent<MeshFilter>().sharedMesh;
            wall.convex = false;
            _target.transform.position = new Vector3(0f, 1f, 6.5f);
            Physics.SyncTransforms();
            Vector3 shoulder = new(0f, 1f, 0f);

            Vector3 reachPoint = MeleeStructuralHitResolver.ReachPoint(wall, shoulder);

            Assert.AreEqual(6f, Vector3.Distance(shoulder, reachPoint), 1e-3f, "the wall's near face, 6 m off");
            Assert.IsFalse(HandReach.IsInRange(shoulder, reachPoint), "out of a hand's reach");
        }
    }
}
