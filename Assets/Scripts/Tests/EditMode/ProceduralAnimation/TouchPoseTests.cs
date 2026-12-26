using System;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Health;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The hug and the pat on the head (health.md §4): the step in to them and back (<see cref="TouchStep"/>), and what the
    /// person touched shows of it (<see cref="TouchReaction"/>).
    /// </summary>
    public class TouchPoseTests
    {
        /// <summary>When the probe's touch starts, after its warm-up.</summary>
        private const float TouchAt = 0.5f;

        /// <summary>Two chests at least this far apart don't go into each other, clothes on, metres.</summary>
        private const float ChestsClear = 0.26f;

        /// <summary>A wrist this far past the middle of someone has its hand on their back, metres.</summary>
        private const float HalfDepth = 0.03f;

        [TestCase(0.55f, false)]
        [TestCase(0.9f, false)]
        [TestCase(1.4f, false)]
        [TestCase(0.9f, true)]
        public void BothHandsCloseBehindThem_AndTheFeetComeBack(float distance, bool leftHand)
        {
            Vector3 chest = new(0f, 1.1f, distance);
            float held = TouchAt + InteractionAnimation.ContactSeconds(InteractionAnimation.Hug) + 0.15f;
            Vector3 left = default;
            Vector3 right = default;
            Vector3[] feetBefore = null;
            Vector3[] feetAfter = null;
            float largest = 0f;
            float nearest = float.PositiveInfinity;
            Vector3[] last = null;
            Touch(InteractionAnimation.Hug, chest, leftHand, 2.6f, (time, body) =>
            {
                ProceduralRig rig = body.Rig;
                Vector3[] hands = { rig.ArmLeft.End.position, rig.ArmRight.End.position };
                Vector3[] feet = { rig.LegLeft.End.position, rig.LegRight.End.position };
                if (time < TouchAt)
                {
                    feetBefore = feet;
                }
                else if (time < held)
                {
                    (left, right) = (hands[0], hands[1]);
                }

                if (last != null)
                {
                    largest = Mathf.Max(largest, Vector3.Distance(last[0], hands[0]), Vector3.Distance(last[1], hands[1]));
                }

                nearest = Mathf.Min(nearest, distance - rig.Chest.position.z);
                last = hands;
                feetAfter = feet;
            });

            Assert.Greater(left.z, distance + HalfDepth, "The left hand is not at their back.");
            Assert.Greater(right.z, distance + HalfDepth, "The right hand is not at their back.");
            Assert.Less(left.x, 0f, "The left arm crossed over.");
            Assert.Greater(right.x, 0f, "The right arm crossed over.");
            Assert.AreEqual(leftHand, left.y > right.y, "The hugging hand goes over the shoulder.");
            Assert.Less(Vector3.Distance(feetBefore[0], feetAfter[0]), 0.03f, "The left foot did not step back.");
            Assert.Less(Vector3.Distance(feetBefore[1], feetAfter[1]), 0.03f, "The right foot did not step back.");
            Assert.Less(largest, 0.13f, "A hand jumped.");
            Assert.Greater(nearest, ChestsClear, "The hugger went into them.");
        }

        [Test]
        public void ATableBetweenThemStopsTheStep()
        {
            const float Near = 0.45f;
            GameObject table = new("Table") { layer = 31 };
            try
            {
                table.AddComponent<BoxCollider>().size = new Vector3(2f, 0.8f, 0.3f);
                table.transform.position = new Vector3(0f, 0.4f, Near + 0.15f);
                Physics.SyncTransforms();
                float furthest = 0f;
                Touch(InteractionAnimation.Hug, new Vector3(0f, 1.1f, 1.2f), false, 1.5f, (_, body) => furthest = Mathf.Max(furthest, body.Rig.Hips.position.z));
                Assert.Less(furthest, Near, "The hips went into the table.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(table);
            }
        }

        [Test]
        public void TheWayIn_StopsShortOfThem_AndSinksToSomeoneSeated()
        {
            AssertNear(new Vector3(0f, 0f, 0.7f), TouchStep.Way(Vector3.zero, 1.1f, new Vector3(0f, 1.1f, 1f), 0.3f, 1f, 0.3f));
            AssertNear(Vector3.zero, TouchStep.Way(Vector3.zero, 1.1f, new Vector3(0f, 1.3f, 0.2f), 0.3f, 1f, 0.3f));
            AssertNear(new Vector3(0f, -0.2f, 0.5f), TouchStep.Way(Vector3.zero, 1.1f, new Vector3(0f, 0.9f, 2f), 0.3f, 0.5f, 0.3f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TheFeetStartAndEndTogetherOnTheFloor_AndAFarOneTakesShorterStrides(bool far)
        {
            float widest = 0f;
            for (int i = 0; i <= 100; i++)
            {
                TouchStep.Feet(i / 100f, far, out float left, out float right, out float leftLift, out float rightLift);
                widest = Mathf.Max(widest, Mathf.Abs(left - right));
                if (i % 100 == 0)
                {
                    Assert.AreEqual(i / 100f, left, 1e-4f);
                    Assert.AreEqual(i / 100f, right, 1e-4f);
                    Assert.AreEqual(0f, leftLift + rightLift, 1e-4f, "Both feet are down.");
                }
            }

            Assert.Less(widest, far ? 0.55f : 0.9f);
        }

        [Test]
        public void TwoWhoHugEachOtherMeetHalfWay()
        {
            const float Apart = 1f;
            Vector3 one = Vector3.zero;
            Vector3 other = Vector3.zero;
            for (int frame = 0; frame < 30; frame++)
            {
                (one, other) = (TouchStep.Follow(one, new Vector3(0f, 0f, Apart - other.z), 1f / 60f), TouchStep.Follow(other, new Vector3(0f, 0f, Apart - one.z), 1f / 60f));
            }

            Assert.AreEqual(Apart, one.z + other.z, 0.01f, "They meet, neither short of the other nor past them.");
        }

        [TestCase(0.6f, false)]
        [TestCase(1.2f, false)]
        [TestCase(0.9f, true)]
        public void APatPutsTheHandOnTopOfTheHead_AndKeepsTheBodyClear(float distance, bool leftHand)
        {
            Vector3 head = new(0f, 1.33f, distance);
            float landed = TouchAt + InteractionAnimation.ContactSeconds(InteractionAnimation.PatHead);
            Vector3 hand = default;
            float nearest = float.PositiveInfinity;
            Touch(InteractionAnimation.PatHead, head, leftHand, 2.4f, (time, body) =>
            {
                ProceduralRig rig = body.Rig;
                nearest = Mathf.Min(nearest, distance - rig.Chest.position.z);
                if (time < landed)
                {
                    hand = (leftHand ? rig.ArmLeft : rig.ArmRight).End.position;
                }
            });

            Assert.Greater(hand.y, head.y + 0.15f, "The hand is not over their face.");
            Assert.Less(Vector2.Distance(new Vector2(hand.x, hand.z), new Vector2(head.x, head.z)), 0.3f, "The fingers don't reach the top of the head.");
            Assert.Greater(nearest, ChestsClear, "The body went into them.");
        }

        [TestCase(HelpTouch.Hug)]
        [TestCase(HelpTouch.PatHead)]
        [TestCase(HelpTouch.Shake)]
        public void WhoeverIsTouchedShowsIt_AndStandsAsBeforeAfterwards(HelpTouch touch)
        {
            Pose before = default;
            Pose after = default;
            float head = 0f;
            float leans = 0f;
            float feet = 0f;
            Vector3 foot = default;
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Name = touch.ToString(),
                Seconds = 3f,
                Warmup = 0.2f,
                // Someone in front of it.
                CombatAt = time => new ProceduralCombatState
                {
                    TouchSequence = time < TouchAt ? 0 : 1, Touch = touch, HasHitDirection = true, HitDirection = Vector3.back, TouchLeftFree = true, TouchRightFree = true,
                },
                Observe = (time, body) =>
                {
                    ProceduralRig rig = body.Rig;
                    Pose now = new(rig.Head.position, rig.Head.rotation);
                    if (time < TouchAt)
                    {
                        before = now;
                        foot = rig.LegLeft.End.position;
                        return;
                    }

                    head = Mathf.Max(head, Quaternion.Angle(before.rotation, now.rotation));
                    leans = Mathf.Max(leans, now.position.z - before.position.z);
                    feet = Mathf.Max(feet, Vector3.Distance(foot, rig.LegLeft.End.position));
                    after = now;
                },
            });

            Assert.Greater(head, 5f, "Nothing shows.");
            Assert.Less(feet, 0.02f, "It stays where it stands.");
            Assert.AreEqual(touch == HelpTouch.Hug, leans > 0.025f, $"Only a hug leans in to them: {leans:0.000}");
            Assert.Less(Vector3.Distance(before.position, after.position), 0.02f);
            Assert.Less(Quaternion.Angle(before.rotation, after.rotation), 4f);
        }

        [Test]
        public void ATouchTravelsAsAFlinchThatNoHitSends()
        {
            foreach (HelpTouch touch in new[] { HelpTouch.Hug, HelpTouch.PatHead, HelpTouch.Shake })
            {
                foreach (bool leftHand in new[] { false, true })
                {
                    uint sent = TriggerCode.Encode(AnimationTriggerId.Flinch, 0, TouchCode.Encode(touch, leftHand));
                    Assert.IsTrue(TouchCode.TryDecode(TriggerCode.Windup(sent), out HelpTouch heard, out bool heardLeft));
                    Assert.AreEqual((touch, leftHand), (heard, heardLeft));
                }
            }

            Assert.IsFalse(TouchCode.TryDecode(0, out _, out _));
            Assert.IsFalse(TouchCode.TryDecode(MeleeSwingAnimation.StruckFlinchCode, out _, out _), "A hit is still a hit.");
        }

        private static void AssertNear(Vector3 expected, Vector3 actual) => Assert.Less(Vector3.Distance(expected, actual), 1e-4f, actual.ToString("0.000"));

        private static void Touch(int gesture, Vector3 target, bool leftHand, float seconds, Action<float, ProceduralHumanoidAnimator> observe)
        {
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Name = "Touch",
                Seconds = seconds,
                Warmup = 0.2f,
                CombatAt = time => time < TouchAt
                    ? new ProceduralCombatState { WeaponInLeftHand = leftHand }
                    : new ProceduralCombatState
                    {
                        Action = ProceduralAction.Interact,
                        ActionVariant = (byte)gesture,
                        ActionSequence = 1,
                        HasActionTarget = true,
                        ActionTarget = target,
                        WeaponInLeftHand = leftHand,
                    },
                Observe = observe,
            });
        }
    }
}
