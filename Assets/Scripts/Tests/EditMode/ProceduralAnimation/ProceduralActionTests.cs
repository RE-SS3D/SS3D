using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Phase 3 pieces of the procedural animator that run without Play Mode: the action curve, key picking, swing timing, the captured swings.</summary>
    public class ProceduralActionTests
    {
        private const string ActionsPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanActions.asset";
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        private GameObject _human;

        [TearDown]
        public void TearDown()
        {
            if (_human != null)
            {
                Object.DestroyImmediate(_human);
            }
        }

        private ProceduralRig CreateRig()
        {
            // Instantiated in Edit Mode, so no component wakes; the bones hold the model's rest pose.
            _human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            Assert.IsTrue(ProceduralRig.TryCreate(_human.transform, out ProceduralRig rig, out string error), error);
            return rig;
        }

        private static HumanoidKeyPose OneBone(float yawDegrees, Vector3 hips = default)
        {
            return new HumanoidKeyPose("Key", hips, Quaternion.identity, new[] { "bone" }, new[] { Quaternion.Euler(0f, yawDegrees, 0f) });
        }

        private static float YawAt(ActionCurve curve, float time)
        {
            Quaternion[] rotations = new Quaternion[1];
            curve.Evaluate(time, rotations, out _, out _);
            return Mathf.DeltaAngle(0f, rotations[0].eulerAngles.y);
        }

        [Test]
        public void ActionCurve_PassesThroughEveryKey()
        {
            float[] times = { 0f, 0.3f, 1f };
            float[] yaws = { 0f, 40f, 90f };
            ActionCurve curve = new(times, new[] { OneBone(yaws[0]), OneBone(yaws[1]), OneBone(yaws[2]) });

            for (int k = 0; k < times.Length; k++)
            {
                Assert.That(YawAt(curve, times[k]), Is.EqualTo(yaws[k]).Within(0.01f), $"Key {k} was missed.");
            }
        }

        [Test]
        public void ActionCurve_MovesSmoothlyThroughAKey()
        {
            // A steady turn over keys spaced unevenly: the curve keeps the pace, with no kink at the middle key.
            ActionCurve curve = new(new[] { 0f, 0.2f, 1f }, new[] { OneBone(0f), OneBone(12f), OneBone(60f) });

            Assert.That(YawAt(curve, 0.6f), Is.EqualTo(36f).Within(0.5f));
            const float step = 0.01f;
            float before = YawAt(curve, 0.2f) - YawAt(curve, 0.2f - step);
            float after = YawAt(curve, 0.2f + step) - YawAt(curve, 0.2f);
            Assert.That(after, Is.EqualTo(before).Within(0.05f), "The speed jumps at the key.");
        }

        [Test]
        public void ActionCurve_HoldsTheEndKeysOutsideTheKeys()
        {
            ActionCurve curve = new(new[] { 0.1f, 0.5f }, new[] { OneBone(10f, Vector3.up), OneBone(50f, Vector3.right) });
            Quaternion[] rotations = new Quaternion[1];

            curve.Evaluate(-1f, rotations, out Vector3 before, out _);
            Assert.That(Mathf.DeltaAngle(0f, rotations[0].eulerAngles.y), Is.EqualTo(10f).Within(0.01f));
            Assert.That(Vector3.Distance(before, Vector3.up), Is.LessThan(1e-4f));
            curve.Evaluate(2f, rotations, out Vector3 after, out _);
            Assert.That(Mathf.DeltaAngle(0f, rotations[0].eulerAngles.y), Is.EqualTo(50f).Within(0.01f));
            Assert.That(Vector3.Distance(after, Vector3.right), Is.LessThan(1e-4f));
        }

        [Test]
        public void ActionKeyPicker_KeepsEverySampleWithinTheTolerance_AndKeepsThePinnedOnes()
        {
            const int count = 101;
            float[] values = new float[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = Mathf.Sin(i * 0.08f) * 0.5f;
            }

            // The miss of straight lines between the keys, for a set of keys.
            float[] Misses(IReadOnlyList<int> keys)
            {
                float[] misses = new float[count];
                for (int k = 0; k + 1 < keys.Count; k++)
                {
                    int a = keys[k];
                    int b = keys[k + 1];
                    for (int i = a; i <= b; i++)
                    {
                        float line = Mathf.Lerp(values[a], values[b], (i - a) / (float)(b - a));
                        misses[i] = Mathf.Abs(line - values[i]);
                    }
                }

                return misses;
            }

            List<int> picked = ActionKeyPicker.Pick(count, new[] { 37 }, 0.01f, Misses, out float worst);

            Assert.That(worst, Is.LessThanOrEqualTo(0.01f));
            Assert.That(Mathf.Max(Misses(picked)), Is.LessThanOrEqualTo(0.01f));
            CollectionAssert.Contains(picked, 0);
            CollectionAssert.Contains(picked, count - 1);
            CollectionAssert.Contains(picked, 37, "The pinned sample is not a key.");
            Assert.That(picked.Count, Is.LessThan(count / 3), "Picked far more keys than a sine needs.");
            CollectionAssert.IsOrdered(picked);
        }

        [Test]
        public void ActionClock_StretchesOnlyTheWindup()
        {
            const float strike = 0.467f;
            float rate = ActionClock.WindupRate(strike, 0.25f);
            Assert.That(rate, Is.EqualTo(strike / 0.25f).Within(1e-4f));

            float time = 0f;
            float real = 0f;
            const float dt = 1f / 60f;
            while (time < strike)
            {
                time = ActionClock.Advance(time, dt, strike, rate);
                real += dt;
            }

            // The strike lands within a frame of the windup, and the follow-through plays at natural speed.
            Assert.That(real, Is.InRange(0.25f, 0.25f + dt + 1e-4f));
            float afterStrike = time;
            time = ActionClock.Advance(time, 0.1f, strike, rate);
            Assert.That(time - afterStrike, Is.EqualTo(0.1f).Within(1e-5f));
        }

        [Test]
        public void ActionClock_SplitsTheFrameThatPassesTheStrike()
        {
            // At twice the speed, 0.1 s of action is left before the strike: 0.05 s real, then 0.05 s at natural speed.
            Assert.That(ActionClock.Advance(0.3f, 0.1f, 0.4f, 2f), Is.EqualTo(0.45f).Within(1e-5f));
        }

        [TestCase(0, 0f)]
        [TestCase(0, 0.1f)]
        [TestCase(1, 0.25f)]
        [TestCase(2, 0.62f)]
        public void ActionClock_WindupRate_IsTheGames(int variant, float windup)
        {
            Assert.IsTrue(MeleeSwingAnimation.TryGetSwing(variant, out MeleeSwingAnimation.Swing swing));

            Assert.That(ActionClock.WindupRate(swing.StrikeSeconds, windup), Is.EqualTo(MeleeSwingAnimation.ComputeWindupRate(variant, windup)).Within(1e-5f));
        }

        [Test]
        public void HumanActions_HoldTheThreeSwings_TimedByTheGamesTable()
        {
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            Assert.IsNotNull(library, $"No action library at {ActionsPath}.");

            foreach (MeleeSwingAnimation.Swing swing in MeleeSwingAnimation.Variants)
            {
                Assert.IsTrue(library.TryGet(swing.StateName, out HumanoidAction action), $"No '{swing.StateName}' captured (viewer: Capture the swings from the twin).");
                Assert.AreEqual(ActionBodyPart.UpperBody, action.Part);
                Assert.That(action.Length, Is.EqualTo(swing.LengthSeconds).Within(1e-4f));
                Assert.IsTrue(action.TryGetMark(HumanoidAction.StrikeMark, out float strike), $"{swing.StateName} has no strike mark.");
                Assert.That(strike, Is.EqualTo(swing.StrikeSeconds).Within(1e-4f));
                Assert.That(action.BlendOutStart, Is.EqualTo(0.9f * swing.LengthSeconds).Within(1e-3f), "Not the controller's exit time.");

                float[] times = action.KeyTimes();
                Assert.That(times.Length, Is.GreaterThan(3));
                Assert.That(times[0], Is.EqualTo(0f).Within(1e-4f));
                Assert.That(times[times.Length - 1], Is.EqualTo(swing.LengthSeconds).Within(1e-4f));
                Assert.That(System.Array.Exists(times, t => Mathf.Abs(t - strike) < 1e-4f), $"{swing.StateName} has no key at its strike.");
                CollectionAssert.IsOrdered(times);
            }
        }

        [Test]
        public void MirroredSwing_PutsTheLeftHandWhereTheRightWasReflected()
        {
            ProceduralRig rig = CreateRig();
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            Assert.IsNotNull(library);
            Assert.IsTrue(library.TryGet(MeleeSwingAnimation.Variants[0].StateName, out HumanoidAction action));
            Assert.IsTrue(action.TryGetMark(HumanoidAction.StrikeMark, out float strike));

            HumanoidKeyPose atStrike = new ActionCurve(action.KeyTimes(), action.KeyPoses).PoseAt(strike);
            HumanoidKeyPose mirrored = rig.Mirror(atStrike, "Mirrored");
            rig.ApplyPose(atStrike);
            Vector3 right = rig.ToRootSpace(rig.ArmRight.End.position);
            rig.ApplyPose(mirrored);
            Vector3 left = rig.ToRootSpace(rig.ArmLeft.End.position);

            Assert.That(Vector3.Distance(left, ProceduralRig.Reflect(right)), Is.LessThan(0.01f));
        }

        [Test]
        public void UpperBodyBones_AreTheUpperBodyMasksBones()
        {
            ProceduralRig rig = CreateRig();
            List<string> names = new();
            foreach (Transform bone in rig.UpperBodyBones())
            {
                names.Add(bone.name);
            }

            foreach (string bone in new[] { HumanoidBoneNames.Spine, HumanoidBoneNames.Chest, HumanoidBoneNames.ShoulderLeft, HumanoidBoneNames.UpperArmRight, HumanoidBoneNames.HandLeft, HumanoidBoneNames.FingerJoint("index", 2, false) })
            {
                CollectionAssert.Contains(names, bone);
            }

            foreach (string bone in new[] { HumanoidBoneNames.Hips, HumanoidBoneNames.Neck, HumanoidBoneNames.Head, HumanoidBoneNames.ThighLeft, HumanoidBoneNames.HoldRight })
            {
                CollectionAssert.DoesNotContain(names, bone);
            }
        }
    }
}
