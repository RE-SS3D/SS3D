using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The Item holds mode's edits worked out from numbers (<see cref="ViewerHoldMath"/>, <see cref="ViewerArmChain"/>,
    /// <see cref="ViewerArmIk"/>): an edit lands where it was asked for from what the hold stores and what the body laid, so a
    /// second edit before the body poses again, or one while a hold is part of the way in, starts from the first.
    /// </summary>
    public class ViewerHoldMathTests
    {
        private const float Degrees = 0.01f;
        private const float Metres = 1e-4f;

        private static readonly Quaternion Before = Quaternion.Euler(20f, -35f, 10f);

        private GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                Object.DestroyImmediate(_root);
            }
        }

        [TestCase(1f)]
        [TestCase(0.6f)]
        [TestCase(0.25f)]
        public void StoredTurnShowsTheWantedRotation(float weight)
        {
            Quaternion wanted = Before * Quaternion.Euler(8f, 5f, -6f);

            Quaternion turn = ViewerHoldMath.ArmTurnFor(Before, wanted, weight);

            AssertSame(wanted, ViewerHoldMath.LaidLocal(Before, turn, weight));
        }

        [TestCase(1f)]
        [TestCase(0.4f)]
        public void BeforeTurnUndoesLaying(float weight)
        {
            Quaternion turn = Quaternion.Euler(-12f, 30f, 4f);

            AssertSame(Before, ViewerHoldMath.BeforeTurn(ViewerHoldMath.LaidLocal(Before, turn, weight), turn, weight));
        }

        [Test]
        public void TwoTurnsBeforeTheBodyPosesAddUp()
        {
            // The body laid the hold once (Before, at 70%); two gizmo steps come before it lays it again.
            const float weight = 0.7f;
            Quaternion parent = Quaternion.Euler(0f, 40f, 15f);
            Quaternion first = Quaternion.AngleAxis(9f, Vector3.up);
            Quaternion second = Quaternion.AngleAxis(-4f, Vector3.right);
            Quaternion stored = Quaternion.Euler(5f, 0f, 0f);
            Quaternion shown = ViewerHoldMath.LaidLocal(Before, stored, weight);

            stored = ViewerHoldMath.ArmTurnFor(Before, ViewerHoldMath.TurnInParent(parent, first, ViewerHoldMath.LaidLocal(Before, stored, weight)), weight);
            stored = ViewerHoldMath.ArmTurnFor(Before, ViewerHoldMath.TurnInParent(parent, second, ViewerHoldMath.LaidLocal(Before, stored, weight)), weight);

            AssertSame(second * first * parent * shown, parent * ViewerHoldMath.LaidLocal(Before, stored, weight));
        }

        [Test]
        public void TurnInParentTurnsTheBoneInTheWorld()
        {
            Quaternion parent = Quaternion.Euler(30f, -60f, 5f);
            Quaternion local = Quaternion.Euler(-10f, 20f, 40f);
            Quaternion turn = Quaternion.AngleAxis(25f, new Vector3(1f, 2f, -1f).normalized);

            AssertSame(turn * parent * local, parent * ViewerHoldMath.TurnInParent(parent, turn, local));
        }

        [Test]
        public void ChainMatchesTheBones()
        {
            ViewerArmChain arm = ViewerArmChain.Of(Arm(out Transform fore, out Transform hand), fore, hand);

            AssertNear(fore.position, arm.Elbow);
            AssertNear(hand.position, arm.Wrist);
            AssertSame(hand.rotation, arm.HandWorld);

            arm.Fore *= Quaternion.AngleAxis(-30f, Vector3.right);
            fore.localRotation = arm.Fore;
            AssertNear(hand.position, arm.Wrist);
            AssertSame(hand.rotation, arm.HandWorld);
        }

        [Test]
        public void ScaleAngleScalesTheAngleAboutTheSameAxis()
        {
            Vector3 axis = new Vector3(0.68f, 0.48f, -0.56f).normalized;

            AssertSame(Quaternion.AngleAxis(45.44f, axis), ViewerHoldMath.ScaleAngle(Quaternion.AngleAxis(11.36f, axis), 4f));
            AssertSame(Quaternion.AngleAxis(-60f, axis), ViewerHoldMath.ScaleAngle(Quaternion.AngleAxis(330f, axis), 2f));

            // A gizmo step's small turn: Quaternion.Angle reads under about 0.03 deg as none, so the angle is read exactly.
            Quaternion small = ViewerHoldMath.ScaleAngle(Quaternion.AngleAxis(0.1f, axis), 5f);
            Assert.That(2f * Mathf.Atan2(new Vector3(small.x, small.y, small.z).magnitude, small.w) * Mathf.Rad2Deg, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(Vector3.Angle(new Vector3(small.x, small.y, small.z), axis), Is.LessThan(0.01f));
        }

        [Test]
        public void SolveReachesATargetInReach()
        {
            ViewerArmChain arm = ViewerArmChain.Of(Arm(out Transform fore, out Transform hand), fore, hand);
            // The wrist swung 25 deg about the shoulder and brought in to 90% of its distance.
            Vector3 target = arm.Shoulder + (Quaternion.AngleAxis(25f, new Vector3(1f, 1f, 0f).normalized) * (arm.Wrist - arm.Shoulder) * 0.9f);
            Quaternion rotation = Quaternion.AngleAxis(20f, Vector3.forward) * arm.HandWorld;

            Assert.That(ViewerArmIk.Solve(arm, target, rotation, out Quaternion upperWorld, out Quaternion foreWorld, out Quaternion handWorld), Is.True);
            arm.SetWorld(upperWorld, foreWorld, handWorld);

            AssertNear(target, arm.Wrist);
            AssertSame(rotation, arm.HandWorld);
        }

        [Test]
        public void SolveStopsShortOfATargetOutOfReach()
        {
            ViewerArmChain arm = ViewerArmChain.Of(Arm(out Transform fore, out Transform hand), fore, hand);
            float reach = (arm.Elbow - arm.Shoulder).magnitude + (arm.Wrist - arm.Elbow).magnitude;
            Vector3 target = arm.Shoulder + (new Vector3(0.3f, -0.8f, 0.5f).normalized * 2f);

            Assert.That(ViewerArmIk.Solve(arm, target, arm.HandWorld, out Quaternion upperWorld, out Quaternion foreWorld, out Quaternion handWorld), Is.True);
            arm.SetWorld(upperWorld, foreWorld, handWorld);

            Vector3 reached = arm.Wrist - arm.Shoulder;
            Assert.That(reached.magnitude, Is.EqualTo(reach * 0.999f).Within(1e-3f));
            Assert.That(Vector3.Angle(reached, target - arm.Shoulder), Is.LessThan(0.05f));
        }

        [Test]
        public void TwoMovesBeforeTheBodyPosesAddUp()
        {
            // Each move starts from the arm the last one wrote, not from the bones (which have not moved yet).
            ViewerArmChain arm = ViewerArmChain.Of(Arm(out Transform fore, out Transform hand), fore, hand);
            Vector3 start = arm.Wrist;
            Vector3 first = new(0.03f, 0f, 0.02f);
            Vector3 second = new(-0.01f, 0.04f, 0f);

            foreach (Vector3 move in new[] { first, second })
            {
                Vector3 position = arm.Wrist;
                Quaternion rotation = arm.HandWorld;
                ViewerHoldMath.TurnAbout(ref position, ref rotation, position, move, Quaternion.identity);
                Assert.That(ViewerArmIk.Solve(arm, position, rotation, out Quaternion upperWorld, out Quaternion foreWorld, out Quaternion handWorld), Is.True);
                arm.SetWorld(upperWorld, foreWorld, handWorld);
            }

            AssertNear(start + first + second, arm.Wrist);
            AssertNear(start, hand.position);
        }

        [Test]
        public void TurnAboutKeepsThePivot()
        {
            Vector3 pivot = new(1f, 2f, 3f);
            Vector3 position = pivot;
            Quaternion rotation = Quaternion.identity;
            Quaternion turn = Quaternion.AngleAxis(90f, Vector3.up);

            ViewerHoldMath.TurnAbout(ref position, ref rotation, pivot, Vector3.zero, turn);

            AssertNear(pivot, position);
            AssertSame(turn, rotation);
        }

        /// <summary>An arm bent at the elbow under a turned shoulder: a 30 cm upper arm and a 25 cm forearm. Returns the upper arm.</summary>
        private Transform Arm(out Transform fore, out Transform hand)
        {
            _root = new GameObject("Shoulder");
            _root.transform.SetPositionAndRotation(new Vector3(0.2f, 1.4f, 0f), Quaternion.Euler(0f, 30f, -10f));
            Transform upper = new GameObject("Upper").transform;
            upper.SetParent(_root.transform, false);
            upper.SetLocalPositionAndRotation(new Vector3(0.05f, 0f, 0f), Quaternion.Euler(0f, 0f, -70f));
            fore = new GameObject("Fore").transform;
            fore.SetParent(upper, false);
            fore.SetLocalPositionAndRotation(new Vector3(0f, 0.3f, 0f), Quaternion.Euler(-60f, 0f, 0f));
            hand = new GameObject("Hand").transform;
            hand.SetParent(fore, false);
            hand.SetLocalPositionAndRotation(new Vector3(0f, 0.25f, 0f), Quaternion.Euler(0f, 15f, 0f));
            return upper;
        }

        private static void AssertSame(Quaternion expected, Quaternion actual)
        {
            Assert.That(Quaternion.Angle(expected, actual), Is.LessThan(Degrees), $"expected {expected.eulerAngles}, got {actual.eulerAngles}");
        }

        private static void AssertNear(Vector3 expected, Vector3 actual)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(Metres), $"expected {expected:F4}, got {actual:F4}");
        }
    }
}
