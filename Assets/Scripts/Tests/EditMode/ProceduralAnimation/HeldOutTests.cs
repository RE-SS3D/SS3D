using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// What is held to someone (hunger.md §3, chemistry §9): the hand goes to their mouth and stays there while they are fed, and an
    /// injector's tip points at the spot it goes into.
    /// </summary>
    public class HeldOutTests
    {
        private const float StartsAt = 0.5f;
        private const float EndsAt = 3f;
        private const float Standoff = 0.06f;

        [TestCase(0.8f)]
        [TestCase(1.2f)]
        [TestCase(1.6f)]
        public void TheHand_StaysAtTheirMouth_UntilTheyHadTheirBite(float distance)
        {
            Vector3 mouth = new(0f, 1.45f, distance);
            float furthest = 0f;
            float lastStep = 0f;
            float largestJerk = 0f;
            float jumpedAt = 0f;
            float feetAtRest = 0f;
            float feetAfter = 0f;
            Vector3 after = default;
            Vector3? last = null;
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Name = "Feed",
                Seconds = 5f,
                Warmup = 0.2f,
                CombatAt = time => time < StartsAt
                    ? default
                    : new ProceduralCombatState
                    {
                        Action = ProceduralAction.Interact,
                        ActionVariant = InteractionAnimation.ToMouth,
                        ActionSequence = 1,
                        HasActionTarget = true,
                        ActionTarget = mouth,
                        Standoff = Standoff,
                        StepsIn = true,
                        // Word of it comes a moment after the hand is there.
                        HoldsReach = time > StartsAt + InteractionAnimation.ContactSeconds(InteractionAnimation.ToMouth) + 0.1f && time < EndsAt,
                    },
                Observe = (time, body) =>
                {
                    Transform fist = body.Rig.HoldRight != null ? body.Rig.HoldRight : body.Rig.ArmRight.End;
                    float feet = (body.Rig.LegLeft.End.position.z + body.Rig.LegRight.End.position.z) * 0.5f;
                    if (time < StartsAt)
                    {
                        feetAtRest = feet;
                    }
                    else if (time > StartsAt + 0.9f && time < EndsAt)
                    {
                        furthest = Mathf.Max(furthest, Vector3.Distance(fist.position, mouth));
                    }

                    // The reach is quick, so a pop is a frame that goes much further than the one before it.
                    float step = last.HasValue ? Vector3.Distance(last.Value, fist.position) : 0f;
                    if (step - lastStep > largestJerk)
                    {
                        (largestJerk, jumpedAt) = (step - lastStep, time - StartsAt);
                    }

                    lastStep = step;

                    last = after = fist.position;
                    feetAfter = feet;
                },
            });

            Assert.Less(furthest, Standoff + 0.05f, "the hand left their mouth");
            Assert.Greater(Vector3.Distance(after, mouth), 0.45f, "the arm never came down");
            Assert.AreEqual(feetAtRest, feetAfter, 0.05f, "the body didn't step back");
            Assert.Less(largestJerk, 0.04f, $"the hand jumped {jumpedAt:0.00} s in");
        }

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

        [Test]
        public void SomeoneOnTheirBack_HasTheirMouthOnTop()
        {
            GameObject body = new("Body");
            try
            {
                Vector3 standing = Mouth.At(new Vector3(0f, 1.6f, 0f), new Vector3(0f, 1.3f, 0f), body.transform);
                Assert.Greater(standing.z, 0.1f, "in front of the face");
                Vector3 lying = Mouth.At(new Vector3(0f, 0.1f, 0.5f), new Vector3(0f, 0.1f, 0.2f), body.transform);
                Assert.Greater(lying.y, 0.2f, "above it");
            }
            finally
            {
                Object.DestroyImmediate(body);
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
