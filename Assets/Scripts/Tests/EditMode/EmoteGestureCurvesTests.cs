using System;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The seven emote gestures as curves (comms.md §5a): each starts and ends at rest with no jump, and stays within what a body
    /// can do. How they look is for the film.
    /// </summary>
    public sealed class EmoteGestureCurvesTests
    {
        private const float Step = 1f / 120f;

        private static readonly EmoteGesture[] Gestures =
            Enum.GetValues(typeof(EmoteGesture)).Cast<EmoteGesture>().Where(gesture => gesture != EmoteGesture.None).ToArray();

        [TestCaseSource(nameof(Gestures))]
        public void StartsAndEndsAtRest_WithoutAJump(EmoteGesture gesture)
        {
            float length = EmoteGestureCurves.Seconds(gesture);
            Assert.That(length, Is.InRange(0.8f, 2.5f));
            float[] last = Angles(EmoteGestureCurves.At(gesture, 0f));
            Assert.That(last, Is.All.EqualTo(0f));
            bool moved = false;
            for (float time = Step; time <= length + Step; time += Step)
            {
                float[] now = Angles(EmoteGestureCurves.At(gesture, time));
                for (int i = 0; i < now.Length; i++)
                {
                    // A head shaken twice a second passes the middle at about 270 degrees a second.
                    Assert.That(Mathf.Abs(now[i] - last[i]), Is.LessThan(i == 0 ? 0.06f : 3f), $"{gesture} at {time:F2} s, value {i}");
                    moved |= Mathf.Abs(now[i]) > 0.9f;
                }

                last = now;
            }

            Assert.IsTrue(moved, "it does something");
            Assert.That(last, Is.All.EqualTo(0f));
        }

        [TestCaseSource(nameof(Gestures))]
        public void StaysWithinTheBody(EmoteGesture gesture)
        {
            for (float time = 0f; time <= EmoteGestureCurves.Seconds(gesture); time += Step)
            {
                EmotePose pose = EmoteGestureCurves.At(gesture, time);
                Assert.That(pose.Weight, Is.InRange(0f, 1f));
                Assert.That(pose.Bow, Is.InRange(0f, 50f));
                Assert.That(pose.HeadPitch, Is.InRange(0f, 30f));
                Assert.That(Mathf.Abs(pose.HeadYaw), Is.LessThan(40f));
                Assert.That(pose.ShoulderLift, Is.InRange(0f, 25f));
                if (pose.Arms == EmoteArmUse.None)
                {
                    continue;
                }

                EmoteArmPose arm = pose.Arm;
                if (arm.Anchor == EmoteAnchor.Shoulder)
                {
                    Assert.That(arm.Wrist.magnitude, Is.InRange(0.3f, 0.99f), $"{gesture}: the wrist is within the arm");
                }

                Vector3 fingers = arm.Fingers.normalized;
                Assert.That(Vector3.Cross(fingers, arm.Palm.normalized).magnitude, Is.GreaterThan(0.7f), $"{gesture}: the palm faces across the fingers");
                Assert.That(Vector3.Cross(arm.Wrist.normalized, arm.Elbow.normalized).magnitude, Is.GreaterThan(0.2f), $"{gesture}: the elbow has a side to bend to");
            }
        }

        [Test]
        public void ClappingHands_MeetAndPart()
        {
            float nearest = float.MaxValue;
            float furthest = 0f;
            for (float time = 0.5f; time < 1.5f; time += Step)
            {
                float apart = EmoteGestureCurves.At(EmoteGesture.Clap, time).Arm.Wrist.x;
                nearest = Mathf.Min(nearest, apart);
                furthest = Mathf.Max(furthest, apart);
            }

            Assert.That(nearest, Is.LessThan(0.1f), "they touch");
            Assert.That(furthest, Is.GreaterThan(0.25f), "and come apart");
        }

        /// <summary>The weight, then each angle as it lands on the bones.</summary>
        private static float[] Angles(EmotePose pose) => new[]
        {
            pose.Weight * (pose.Arms != EmoteArmUse.None || pose.Bow > 0f ? 1f : 0f), pose.Weight * pose.Bow, pose.Weight * pose.HeadPitch,
            pose.Weight * pose.HeadYaw, pose.Weight * pose.HeadRoll, pose.Weight * pose.ShoulderLift,
        };
    }
}
