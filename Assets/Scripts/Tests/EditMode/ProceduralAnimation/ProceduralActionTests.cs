using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Phase 3 pieces of the procedural animator that run without Play Mode: the action curve, key picking, swing timing,
    /// the captured swings and throws, the throw twist and the viewer's held facing.
    /// </summary>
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
        public void ActionCurve_ClampedStaysBetweenItsKeys()
        {
            // A fast frame, then a long slow stretch: the parabola's slope carries the frame's speed into the stretch.
            float[] times = { 0f, 0.033f, 0.6f };
            HumanoidKeyPose[] keys = { OneBone(0f), OneBone(30f), OneBone(40f) };
            ActionCurve clamped = new(times, keys, clamped: true);
            ActionCurve loose = new(times, keys);

            float loosest = 0f;
            for (float time = times[1]; time <= times[2]; time += 0.01f)
            {
                Assert.That(YawAt(clamped, time), Is.InRange(29.99f, 40.01f), $"Past its keys at {time:0.000} s.");
                loosest = Mathf.Max(loosest, YawAt(loose, time));
            }

            Assert.That(loosest, Is.GreaterThan(60f), "Nothing to clamp: the keys no longer show the overshoot.");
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

        [TestCase(0.01f, 0.04f)]
        [TestCase(0.08f, 0f)]
        public void ActionClock_ABlowHoldsAtItsStrike(float past, float left)
        {
            const float strike = 0.2f;
            const float rate = 2f;
            const float pause = 0.05f;
            float time = strike + (past * rate);

            Assert.That(ActionClock.PauseAtStrike(ref time, strike, rate, pause), Is.EqualTo(left).Within(1e-5f));
            Assert.That(time, Is.EqualTo(strike + (Mathf.Max(0f, past - pause) * rate)).Within(1e-5f));
        }

        [Test]
        public void ActionClock_AReachArrivesWhenTheServerLandsIt()
        {
            foreach (int clip in new[] { InteractionAnimation.Reach, InteractionAnimation.Shove, InteractionAnimation.FloorPickup, InteractionAnimation.FloorPutDown })
            {
                // The take's own contact is the clip's, later than the game's for a reach (ReachPace).
                Assert.IsTrue(InteractionAnimation.TryGetClip(clip, out InteractionAnimation.Clip entry));
                float rate = ActionClock.ReachRate(entry.ContactSeconds, clip);
                Assert.That(entry.ContactSeconds / rate, Is.EqualTo(InteractionAnimation.ContactSeconds(clip)).Within(1e-4f), entry.StateName);
            }

            float light = InteractionAnimation.All[InteractionAnimation.LightSwitch].ContactSeconds;
            Assert.That(ActionClock.ReachRate(light, InteractionAnimation.LightSwitch), Is.EqualTo(1f), "No reach: its own speed.");
        }

        [Test]
        public void ActionClock_AReachBlendsInLonger_ButIsDoneByItsContact()
        {
            Assert.That(ActionClock.ReachBlendIn(0.1f, 0.3f), Is.EqualTo(0.15f).Within(1e-5f), "The eased blend is not longer.");
            foreach (int clip in new[] { InteractionAnimation.Reach, InteractionAnimation.Shove, InteractionAnimation.FloorPickup, InteractionAnimation.FloorPutDown })
            {
                float contact = InteractionAnimation.ContactSeconds(clip);
                Assert.That(ActionClock.ReachBlendIn(InteractionAnimation.EntrySeconds, contact), Is.LessThan(contact), $"Clip {clip} is still blending in at contact.");
            }
        }

        [Test]
        public void ActionClock_ASwingHasBlendedInByItsStrike()
        {
            Assert.That(ActionClock.SwingBlendIn(0.1f, 0.06f), Is.LessThan(0.06f));
            Assert.That(ActionClock.SwingBlendIn(0.1f, 0.06f, punch: true), Is.EqualTo(0.06f).Within(1e-5f));
            Assert.That(ActionClock.SwingBlendIn(0.1f, 0.35f), Is.EqualTo(0.1f).Within(1e-5f), "A slow swing keeps its take's.");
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
        public void HumanActions_HoldTheTwoThrows_TimedByTheGamesTable()
        {
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            Assert.IsNotNull(library, $"No action library at {ActionsPath}.");

            for (int variant = 0; variant < ThrowAnimation.Variants.Length; variant++)
            {
                ThrowAnimation.Clip clip = ThrowAnimation.Variants[variant];
                Assert.IsTrue(library.TryGet(clip.StateName, out HumanoidAction action), $"No '{clip.StateName}' captured (viewer: Capture the throws from the twin).");
                Assert.AreEqual(ActionBodyPart.UpperBody, action.Part);
                Assert.That(action.Length, Is.EqualTo(clip.LengthSeconds).Within(1e-4f));
                Assert.IsFalse(action.TryGetMark(HumanoidAction.StrikeMark, out _), $"{clip.StateName} has a strike: its tempo would stretch.");
                Assert.IsTrue(action.TryGetMark(HumanoidAction.ReleaseMark, out float release), $"{clip.StateName} has no release mark.");
                Assert.That(release, Is.EqualTo(clip.ReleaseSeconds).Within(1e-4f));
                Assert.That(action.BlendInSeconds, Is.EqualTo(ThrowAnimation.EntrySeconds).Within(1e-4f));
                // The game hands a throw back in Peaceful by fading the Upper Body layer from PlaySeconds over the reach fade.
                Assert.That(action.BlendOutStart, Is.EqualTo(ThrowAnimation.PlaySeconds(variant)).Within(1e-3f), "Not the game's hand-back.");
                Assert.That(action.BlendOutSeconds, Is.EqualTo(InteractionAnimation.LayerFadeOutSeconds).Within(1e-4f));

                float[] times = action.KeyTimes();
                Assert.That(times.Length, Is.GreaterThan(3));
                Assert.That(times[0], Is.EqualTo(0f).Within(1e-4f));
                Assert.That(times[times.Length - 1], Is.EqualTo(clip.LengthSeconds).Within(1e-4f));
                Assert.That(System.Array.Exists(times, t => Mathf.Abs(t - release) < 1e-4f), $"{clip.StateName} has no key at its release.");
                CollectionAssert.IsOrdered(times);
            }
        }

        [TestCase(0f, 30f, 1f, 30f)]
        [TestCase(0f, 120f, 1f, 70f)]
        [TestCase(0f, -100f, 0.5f, -35f)]
        [TestCase(350f, 10f, 1f, 20f)]
        [TestCase(90f, 90f, 1f, 0f)]
        public void ThrowTwist_TurnsByWhatTheFacingLeaves_UpToSeventyDegrees(float bodyYaw, float targetYaw, float blend, float expected)
        {
            Assert.That(ThrowTwistLayer.ThrowTwistTarget(bodyYaw, targetYaw, 70f, blend), Is.EqualTo(expected).Within(1e-3f));
        }

        [Test]
        public void HeldFacing_KeepsAStandingBodyTurned_AndWalkingInPeacefulEndsIt()
        {
            // As HumanoidController.HoldFacing for a throw: the body eases round to the target quickly and stays while it stands.
            ViewerLocomotionDriver driver = new() { Tuning = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath).GetComponentInChildren<HumanoidController>(true).Tuning };
            driver.HoldFacing(90f, 2f);
            driver.Tick(ViewerProgram.Manual, Vector2.zero, false, false, 0f, null, 1f / 60f);
            Assert.That(driver.Yaw, Is.GreaterThan(0.5f).And.LessThan(89f), "The held facing snapped, or did not turn.");
            for (int i = 0; i < 60; i++)
            {
                driver.Tick(ViewerProgram.Manual, Vector2.zero, false, false, 0f, null, 1f / 60f);
            }

            Assert.That(driver.Yaw, Is.EqualTo(90f).Within(0.1f), "Standing, the held facing let go early or did not reach its yaw.");
            Assert.IsTrue(driver.IsFacingHeld);

            for (int i = 0; i < 30; i++)
            {
                driver.Tick(ViewerProgram.Manual, Vector2.up, false, false, 0f, null, 1f / 60f);
            }

            Assert.IsFalse(driver.IsFacingHeld, "Walking in Peaceful kept the held facing.");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(driver.Yaw, 0f)), Is.LessThan(10f), "The body did not turn to its movement.");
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

        [Test]
        public void WholeBodyBones_AreEveryBoneBelowTheHips_ButTheItemDisplays()
        {
            ProceduralRig rig = CreateRig();
            List<string> names = new();
            foreach (Transform bone in rig.WholeBodyBones())
            {
                names.Add(bone.name);
            }

            foreach (string bone in new[] { HumanoidBoneNames.Spine, HumanoidBoneNames.Head, HumanoidBoneNames.ThighLeft, HumanoidBoneNames.FootRight, HumanoidBoneNames.HandLeft })
            {
                CollectionAssert.Contains(names, bone);
            }

            foreach (string bone in new[] { HumanoidBoneNames.Hips, HumanoidBoneNames.HoldLeft, HumanoidBoneNames.HoldRight })
            {
                CollectionAssert.DoesNotContain(names, bone);
            }
        }

        [Test]
        public void HumanActions_HoldTheInteractions_TimedByTheGamesTable()
        {
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            Assert.IsNotNull(library, $"No action library at {ActionsPath}.");

            foreach (InteractionAnimation.Clip clip in InteractionAnimation.All)
            {
                Assert.IsTrue(library.TryGet(clip.StateName, out HumanoidAction action), $"No '{clip.StateName}' captured (viewer: Capture the interactions from the twin).");
                float[] times = action.KeyTimes();
                Assert.That(times.Length, Is.GreaterThan(3));
                Assert.That(times[0], Is.EqualTo(0f).Within(1e-4f));
                Assert.That(times[times.Length - 1], Is.EqualTo(action.Length).Within(1e-4f));
                CollectionAssert.IsOrdered(times);

                if (clip.Loop)
                {
                    Assert.AreEqual(ActionBodyPart.Loop, action.Part, clip.StateName);
                    Assert.That(action.Length, Is.EqualTo(clip.LengthSeconds).Within(1e-4f));
                    Assert.That(action.BlendInSeconds, Is.EqualTo(InteractionAnimation.KneelBlendSeconds).Within(1e-4f));
                    Assert.That(action.BlendOutSeconds, Is.EqualTo(InteractionAnimation.KneelBlendSeconds).Within(1e-4f));
                    Assert.That(action.Marks.Count, Is.EqualTo(0), $"{clip.StateName} is a loop: no marks.");
                    continue;
                }

                Assert.That(action.BlendInSeconds, Is.EqualTo(InteractionAnimation.EntrySeconds).Within(1e-4f));
                if (clip.WaitsForContact)
                {
                    Assert.IsTrue(action.TryGetMark(HumanoidAction.ContactMark, out float contact), $"{clip.StateName} has no contact mark.");
                    Assert.That(contact, Is.EqualTo(clip.ContactSeconds).Within(1e-4f));
                    Assert.That(System.Array.Exists(times, t => Mathf.Abs(t - contact) < 1e-4f), $"{clip.StateName} has no key at its contact.");
                }
                else
                {
                    Assert.IsFalse(action.TryGetMark(HumanoidAction.ContactMark, out _), $"{clip.StateName} is instant: no contact.");
                }

                if (clip.FullBody)
                {
                    Assert.AreEqual(ActionBodyPart.WholeBody, action.Part, clip.StateName);
                    Assert.That(action.Length, Is.EqualTo(clip.LengthSeconds).Within(1e-4f));
                    Assert.That(action.BlendOutStart, Is.EqualTo(InteractionAnimation.ExitTime * clip.LengthSeconds).Within(1e-3f), "Not the controller's exit time.");
                    Assert.That(action.BlendOutSeconds, Is.EqualTo(InteractionAnimation.ExitSeconds).Within(1e-4f));
                    continue;
                }

                // A reach plays through its return segment (the controller's crossfade into it) and fades as the
                // orchestrator fades the Upper Body layer after it in Peaceful.
                float length = clip.HasReturn ? clip.LengthSeconds - InteractionAnimation.ReturnBlendSeconds + clip.ReturnSeconds : clip.LengthSeconds;
                Assert.AreEqual(ActionBodyPart.UpperBody, action.Part, clip.StateName);
                Assert.That(action.Length, Is.EqualTo(length).Within(1e-4f), clip.StateName);
                Assert.That(action.BlendOutStart, Is.EqualTo(Mathf.Min(clip.PlaySeconds, length)).Within(1e-3f), "Not the layer's fade.");
                Assert.That(action.BlendOutSeconds, Is.EqualTo(InteractionAnimation.LayerFadeOutSeconds).Within(1e-4f));
            }
        }

        [Test]
        public void CyclicCurve_RunsOnAcrossTheWrap_WithoutAKink()
        {
            // One cycle of a lopsided sway (the last key is the first again): rising faster out of the wrap than into it, so
            // a one-shot curve's one-sided end slopes would kink there.
            const float cycle = 2f;
            float[] times = { 0f, 0.5f, 1f, 1.5f, 2f };
            HumanoidKeyPose[] keys = { OneBone(0f), OneBone(30f), OneBone(10f), OneBone(-20f), OneBone(0f) };
            ActionCurve looping = new(times, keys, true);
            ActionCurve once = new(times, keys);
            Quaternion[] pose = new Quaternion[1];

            float Yaw(ActionCurve curve, float t)
            {
                curve.Evaluate(t, pose, out _, out _);
                return Mathf.DeltaAngle(0f, pose[0].eulerAngles.y);
            }

            Assert.IsTrue(looping.Cyclic);
            Assert.That(Yaw(looping, cycle + 0.3f), Is.EqualTo(Yaw(looping, 0.3f)).Within(1e-3f), "The cycle does not wrap.");

            // The speed just before the wrap carries on just after it; the one-shot curve's end slopes are one-sided.
            const float h = 0.02f;
            float before = (Yaw(looping, cycle) - Yaw(looping, cycle - h)) / h;
            float after = (Yaw(looping, h) - Yaw(looping, 0f)) / h;
            Assert.That(after, Is.EqualTo(before).Within(Mathf.Abs(before) * 0.1f + 0.5f), "The loop kinks at its wrap.");
            Assert.That(before, Is.GreaterThan(10f), "The sway should be rising through the wrap.");
            float onceBefore = (Yaw(once, cycle) - Yaw(once, cycle - h)) / h;
            float onceAfter = (Yaw(once, h) - Yaw(once, 0f)) / h;
            Assert.That(Mathf.Abs(onceAfter - onceBefore), Is.GreaterThan(5f), "The test's keys are too even to tell a wrap from two ends.");
        }

        [Test]
        public void Reach_CarriesTheHandAtMostItsLimit_InFromTheStartAndOutAfterContact()
        {
            Vector3 hand = new(0.2f, 1f, 0.4f);
            Assert.That(Vector3.Distance(ReachSolver.ReachCorrection(hand, hand + new Vector3(0f, -0.1f, 0.1f), 0.3f), new Vector3(0f, -0.1f, 0.1f)), Is.LessThan(1e-5f));
            Vector3 far = ReachSolver.ReachCorrection(hand, hand + new Vector3(0f, 0.8f, 0f), 0.3f);
            Assert.That(far.magnitude, Is.EqualTo(0.3f).Within(1e-5f), "A target beyond the limit is reached only as far as the limit.");
            Assert.That(far.normalized.y, Is.EqualTo(1f).Within(1e-5f));

            const float contact = 0.4f;
            const float recovery = 0.35f;
            Assert.That(ReachSolver.ReachWeight(0f, contact, recovery), Is.EqualTo(0f).Within(1e-5f));
            Assert.That(ReachSolver.ReachWeight(contact * 0.5f, contact, recovery), Is.InRange(0.3f, 0.7f));
            Assert.That(ReachSolver.ReachWeight(contact, contact, recovery), Is.EqualTo(1f).Within(1e-5f), "The hand is on the target at contact.");
            Assert.That(ReachSolver.ReachWeight(contact + recovery, contact, recovery), Is.EqualTo(0f).Within(1e-5f));
        }

        [Test]
        public void PistolShotKick_MatchesTheGamesPeakAndLength()
        {
            ProceduralBodySettings body = new();
            SpringKick kick = default;
            kick.Kick(Recoil.KickSpeed(body.ShotKick));
            float peak = 0f;
            float peakTime = 0f;
            float lastOverTenth = 0f;
            const float step = 1f / 240f;
            for (float t = step; t < 1f; t += step)
            {
                float degrees = kick.Step(step, body.ShotKick) * body.PistolKickDegrees;
                if (degrees > peak)
                {
                    peak = degrees;
                    peakTime = t;
                }

                if (degrees > 0.1f)
                {
                    lastOverTenth = t;
                }
            }

            // PistolStanceAnimation.EvaluateShotKick: up to its peak at its rise time, under 0.1 degrees by its total.
            Assert.That(peak, Is.EqualTo(PistolStanceAnimation.ShotKickDegrees).Within(0.05f));
            Assert.That(peakTime, Is.EqualTo(PistolStanceAnimation.ShotKickRiseSeconds).Within(0.005f));
            Assert.That(lastOverTenth, Is.LessThan(PistolStanceAnimation.ShotKickTotalSeconds));
            float gameOverTenth = PistolStanceAnimation.ShotKickRiseSeconds + (PistolStanceAnimation.ShotKickDecaySeconds * Mathf.Log(PistolStanceAnimation.ShotKickDegrees / 0.1f));
            Assert.That(lastOverTenth, Is.EqualTo(gameOverTenth).Within(0.03f), "Settles about when the game's kick does.");
        }

        [Test]
        public void Flinch_GrowsWithStrength_AndAStaggerJoltsHardest()
        {
            ProceduralBodySettings body = new();
            float previous = 0f;
            for (int strength = 0; strength <= 3; strength++)
            {
                float degrees = HitReactions.FlinchDegrees(strength, body);
                Assert.That(degrees, Is.GreaterThan(previous), $"Strength {strength} jolts harder than the one below.");
                previous = degrees;
            }

            Assert.That(HitReactions.FlinchDegrees(0, body), Is.EqualTo(body.FlinchMinDegrees));
            Assert.That(HitReactions.FlinchDegrees(3, body), Is.EqualTo(body.FlinchMaxDegrees));
            Assert.That(body.StaggerDegrees, Is.GreaterThan(body.FlinchMaxDegrees));
            Assert.That(body.StaggerShove, Is.GreaterThan(body.FlinchMaxShove), "A stagger shoves the hips furthest.");
            // Longer than decision 20's 30 cm, which read as a slight bump (2026-11-30), and still one step.
            Assert.That(body.StumbleDistance, Is.InRange(0.4f, 0.65f));
        }

        [Test]
        public void HitWithoutADirection_PushesTheBodyBackward()
        {
            Vector3 facing = new(1f, 0f, 1f);
            Vector3 push = HitReactions.PushDirection(false, Vector3.zero, facing);
            Assert.That(Vector3.Distance(push, -facing.normalized), Is.LessThan(1e-5f), "The game sends no direction yet: from the front.");

            push = HitReactions.PushDirection(true, new Vector3(0f, -3f, 2f), facing);
            Assert.That(Vector3.Distance(push, Vector3.forward), Is.LessThan(1e-5f), "Along the hit, flat.");
        }

        [Test]
        public void FlinchSpring_PeaksAtTheFlinch_ThenSettles()
        {
            ProceduralBodySettings body = new();
            SpringKick kick = default;
            float degrees = HitReactions.FlinchDegrees(3, body);
            kick.Kick(degrees * Recoil.KickSpeed(body.FlinchSpring));
            float peak = 0f;
            float last = 0f;
            for (float t = 0f; t < 1.5f; t += 1f / 60f)
            {
                last = kick.Step(1f / 60f, body.FlinchSpring);
                peak = Mathf.Max(peak, last);
            }

            // Sampled at 60 Hz, so the crest can fall between two samples.
            Assert.That(peak, Is.EqualTo(degrees).Within(0.003f * degrees));
            Assert.That(Mathf.Abs(last), Is.LessThan(0.5f), "A flinch is over within a second and a half.");
        }

        [Test]
        public void HumanActions_HoldTheReload_TimedByTheClipTable()
        {
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            Assert.IsNotNull(library, $"No action library at {ActionsPath}.");
            Assert.IsTrue(library.TryGet(ActionPlayer.ReloadActionName, out HumanoidAction action),
                "No reload captured (viewer: Capture the reload from the twin).");

            Assert.AreEqual(ActionBodyPart.UpperBody, action.Part);
            Assert.That(action.Length, Is.EqualTo(RifleReloadClipTiming.ClipSeconds).Within(1e-4f));
            // The controller's transitions: in over 0.1 s, out from the ready time over 0.15 s.
            Assert.That(action.BlendInSeconds, Is.EqualTo(0.1f).Within(1e-4f));
            Assert.That(action.BlendOutStart, Is.EqualTo(RifleReloadClipTiming.ReadySeconds).Within(1e-3f));
            Assert.That(action.BlendOutSeconds, Is.EqualTo(0.15f).Within(1e-4f));

            float[] times = action.KeyTimes();
            Assert.That(action.Marks.Count, Is.EqualTo(ViewerGuns.ReloadMarks.Length));
            foreach ((string name, float seconds) in ViewerGuns.ReloadMarks)
            {
                Assert.IsTrue(action.TryGetMark(name, out float mark), $"The reload has no '{name}' mark.");
                Assert.That(mark, Is.EqualTo(seconds).Within(1e-4f), name);
                Assert.That(System.Array.Exists(times, t => Mathf.Abs(t - mark) < 1e-4f), $"The reload has no key at {name}.");
            }

            Assert.IsFalse(action.TryGetMark(HumanoidAction.StrikeMark, out _) || action.TryGetMark(HumanoidAction.ReleaseMark, out _)
                || action.TryGetMark(HumanoidAction.ContactMark, out _), "The reload has only its own marks.");
        }
    }
}
