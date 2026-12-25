using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    public class TwoBoneChainTests
    {
        private GameObject _root;
        private Transform _upper;
        private Transform _lower;
        private Transform _end;

        [SetUp]
        public void SetUp()
        {
            // A straight leg: hip at 1 m, knee at 0.5 m, ankle on the floor, bending forward (+Z).
            _root = new GameObject("Chain");
            _upper = new GameObject("Upper").transform;
            _upper.SetParent(_root.transform, false);
            _upper.position = new Vector3(0f, 1f, 0f);
            _lower = new GameObject("Lower").transform;
            _lower.SetParent(_upper, false);
            _lower.position = new Vector3(0f, 0.5f, 0f);
            _end = new GameObject("End").transform;
            _end.SetParent(_lower, false);
            _end.position = Vector3.zero;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
        }

        [Test]
        public void Solve_ReachableTarget_EndReachesTargetAndBendsTowardPole()
        {
            TwoBoneChain chain = new(_upper, _lower, _end, Vector3.forward);
            Vector3 target = new(0.1f, 0.35f, 0.2f);

            chain.Solve(target, Vector3.forward);

            Assert.That(Vector3.Distance(_end.position, target), Is.LessThan(0.001f));
            Vector3 line = (target - _upper.position).normalized;
            Vector3 knee = _lower.position - _upper.position;
            Vector3 kneeOffset = knee - (line * Vector3.Dot(knee, line));
            Assert.That(Vector3.Dot(kneeOffset, Vector3.forward), Is.GreaterThan(0.05f), "Knee should bend toward the pole.");
        }

        [Test]
        public void Solve_ByAWeight_StartsFromThePoseAndEndsSolved()
        {
            TwoBoneChain chain = new(_upper, _lower, _end, Vector3.forward);
            Vector3 target = new(0.1f, 0.35f, 0.2f);
            // Bent away from the pole a solve lays the joint on.
            chain.Solve(target, Vector3.right);
            Vector3 joint = _lower.position;

            chain.Solve(target, Vector3.forward, 0.01f);
            Assert.That(Vector3.Distance(_lower.position, joint), Is.LessThan(0.02f), "Barely begun, the joint barely moves.");

            chain.Solve(target, Vector3.forward, 1f);
            Assert.That(Vector3.Distance(_lower.position, chain.JointFor(_upper.position, target, Vector3.forward)), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(_end.position, target), Is.LessThan(0.001f));
        }

        [Test]
        public void JointFor_IsWhereSolvePutsTheJoint_AndMovesNothing()
        {
            TwoBoneChain chain = new(_upper, _lower, _end, Vector3.forward);
            (Vector3 Target, Vector3 Pole)[] cases =
            {
                (new Vector3(0.1f, 0.35f, 0.2f), Vector3.forward),
                (new Vector3(-0.2f, 0.4f, 0.3f), new Vector3(1f, 0f, 0.4f)),
                (new Vector3(0f, -2f, 0f), Vector3.forward),
                (new Vector3(0.05f, 0.95f, 0.02f), Vector3.right),
            };

            foreach ((Vector3 target, Vector3 pole) in cases)
            {
                Vector3 before = _lower.position;
                Vector3 joint = chain.JointFor(_upper.position, target, pole);
                Assert.AreEqual(before, _lower.position, "Asking where the joint goes moved it.");
                chain.Solve(target, pole);
                Assert.That(Vector3.Distance(joint, _lower.position), Is.LessThan(0.0005f), $"Joint for {target} toward {pole}.");
            }
        }

        [Test]
        public void Solve_KeepsBoneLengths()
        {
            TwoBoneChain chain = new(_upper, _lower, _end, Vector3.forward);

            chain.Solve(new Vector3(-0.2f, 0.4f, 0.3f), Vector3.forward);

            Assert.AreEqual(0.5f, Vector3.Distance(_upper.position, _lower.position), 0.0001f);
            Assert.AreEqual(0.5f, Vector3.Distance(_lower.position, _end.position), 0.0001f);
        }

        [Test]
        public void Solve_UnreachableTarget_PointsFullyExtendedAtTarget()
        {
            TwoBoneChain chain = new(_upper, _lower, _end, Vector3.forward);
            Vector3 target = new(3f, -2f, 1f);

            chain.Solve(target, Vector3.forward);

            Vector3 toTarget = (target - _upper.position).normalized;
            Vector3 toEnd = _end.position - _upper.position;
            Assert.AreEqual(1f, toEnd.magnitude, 0.002f);
            Assert.That(Vector3.Angle(toTarget, toEnd), Is.LessThan(0.5f));
        }

        [Test]
        public void Solve_KneeStaysInTheBendPlane()
        {
            TwoBoneChain chain = new(_upper, _lower, _end, Vector3.forward);
            Vector3[] targets =
            {
                new(0.2f, 0.3f, 0.1f),
                new(-0.3f, 0.5f, 0.4f),
                new(0.1f, 0.2f, -0.3f),
                new(0f, 0.6f, 0f),
            };

            foreach (Vector3 target in targets)
            {
                Vector3 pole = new Vector3(0.3f, 0f, 1f).normalized;
                chain.Solve(target, pole);

                Vector3 planeNormal = Vector3.Cross(target - _upper.position, pole).normalized;
                float outOfPlane = Vector3.Dot(_lower.position - _upper.position, planeNormal);
                Assert.That(Mathf.Abs(outOfPlane), Is.LessThan(0.001f), $"Knee left the bend plane for target {target}.");
                // The lower bone turns about the hinge only: the hinge is perpendicular to both bones.
                Assert.That(Mathf.Abs(Vector3.Dot(chain.HingeWorld, (_end.position - _lower.position).normalized)), Is.LessThan(0.01f));
            }
        }

        [Test]
        public void Shift_ToWhereTheEndIs_LeavesAPoseSolveWouldNotLayAsItIs()
        {
            TwoBoneChain chain = new(_upper, _lower, _end, Vector3.forward);
            // Bent sideways, out of the hinge's plane, as a captured stance can be.
            _lower.rotation = Quaternion.AngleAxis(60f, Vector3.forward) * _lower.rotation;
            Quaternion upper = _upper.rotation;
            Quaternion lower = _lower.rotation;

            chain.Shift(_end.position);

            Assert.That(Quaternion.Angle(upper, _upper.rotation), Is.LessThan(0.1f));
            Assert.That(Quaternion.Angle(lower, _lower.rotation), Is.LessThan(0.1f));
        }

        [Test]
        public void Shift_SmallMove_ReachesTargetAndBarelyMovesTheJoint()
        {
            TwoBoneChain chain = new(_upper, _lower, _end, Vector3.forward);
            _lower.rotation = Quaternion.AngleAxis(60f, Vector3.forward) * _lower.rotation;
            Vector3 knee = _lower.position;
            Vector3 target = _end.position + new Vector3(0f, 0.01f, -0.01f);

            chain.Shift(target);

            Assert.That(Vector3.Distance(_end.position, target), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(_lower.position, knee), Is.LessThan(0.03f));
        }

        [Test]
        public void Flex_PositiveBendsTheJointAwayFromTheBendDirection()
        {
            TwoBoneChain chain = new(_upper, _lower, _end, Vector3.forward);

            chain.Flex(45f);

            // A knee bending forward carries the foot backward.
            Assert.That(_end.position.z, Is.LessThan(-0.2f));
        }
    }
}
