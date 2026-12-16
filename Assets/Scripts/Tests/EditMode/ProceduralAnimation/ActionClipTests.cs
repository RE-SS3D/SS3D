using System;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// Action clips (Documents/plans/action-clip-editor.plan.md): a take converted to editable arm keys plays as the take did, the
    /// left hand plays the right hand's clip mirrored, and key edits keep the keys in order.
    /// </summary>
    public class ActionClipTests
    {
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const string ActionsPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanActions.asset";

        private GameObject _human;

        [TearDown]
        public void TearDown()
        {
            if (_human != null)
            {
                Object.DestroyImmediate(_human);
            }
        }

        [Test]
        public void Convert_Punch_KeepsTheStrikeAsAKey_AndPlaysNearTheTake()
        {
            ProceduralRig rig = MakeRig();
            HumanoidAction take = Punch();
            ActionClip clip = ActionClipConversion.Convert(rig, take);

            Assert.AreEqual(take.Name, clip.Name);
            Assert.Less(clip.Arm.Keys.Count, take.Keys.Count, "The conversion kept every key of the take.");
            Assert.IsTrue(take.TryGetMark(HumanoidAction.StrikeMark, out float strike));
            Assert.IsTrue(clip.Arm.Keys.Exists(key => Mathf.Abs(key.Time - strike) < 1e-3f), "The strike is not a key.");

            PreparedClip prepared = PreparedClip.Prepare(rig, Array.Empty<Transform>(), clip, false);
            ActionCurve curve = new(take.KeyTimes(), take.KeyPoses);
            Transform anchor = rig.ShoulderRight.parent;
            float worst = 0f;
            foreach (float time in ActionClipConversion.SampleTimes(take))
            {
                rig.ApplyPose(curve.PoseAt(time));
                Vector3 taken = Quaternion.Inverse(anchor.rotation) * (rig.ArmRight.End.position - anchor.position);
                prepared.Pose(rig, time);
                Vector3 played = Quaternion.Inverse(anchor.rotation) * (rig.ArmRight.End.position - anchor.position);
                float miss = Vector3.Distance(taken, played);
                worst = Mathf.Max(worst, miss);
                if (Mathf.Abs(time - strike) < 1e-3f)
                {
                    Assert.Less(miss, 0.005f, "The fist is off the take's at the strike.");
                }
            }

            Assert.Less(worst, ActionClipConversion.PositionTolerance + 0.01f, $"The clip's wrist strays {worst * 100f:0.0} cm from the take's.");
        }

        [Test]
        public void MirroredClip_PutsTheLeftWristWhereTheRightOneIs_Reflected()
        {
            ProceduralRig rig = MakeRig();
            HumanoidAction take = Punch();
            ActionClip clip = ActionClipConversion.Convert(rig, take);
            PreparedClip right = PreparedClip.Prepare(rig, Array.Empty<Transform>(), clip, false);
            PreparedClip left = PreparedClip.Prepare(rig, Array.Empty<Transform>(), clip, true);
            take.TryGetMark(HumanoidAction.StrikeMark, out float strike);
            foreach (float time in new[] { 0f, strike, take.Length * 0.6f })
            {
                rig.ResetToRest();
                right.Pose(rig, time);
                Vector3 rightWrist = rig.ToRootSpace(rig.ArmRight.End.position);
                rig.ResetToRest();
                left.Pose(rig, time);
                Vector3 leftWrist = rig.ToRootSpace(rig.ArmLeft.End.position);
                Assert.Less(Vector3.Distance(ProceduralRig.Reflect(rightWrist), leftWrist), 0.01f, $"At {time:0.000} s the left wrist is not the right one reflected.");
            }
        }

        [Test]
        public void Keys_StayInOrder_KeepTwo_AndMoveNoFurtherThanTheirNeighbours()
        {
            ActionClipArm arm = new(false, new[] { "hand_r" }, new[]
            {
                Key(0f), Key(0.5f), Key(1f),
            }, Vector3.zero, Vector3.forward);
            ActionClip clip = new("Test", new[] { arm });
            int version = clip.Version;

            Assert.AreEqual(1, clip.InsertKey(arm, Key(0.25f)));
            Assert.Greater(clip.Version, version, "An edit did not change the version.");
            Assert.AreEqual(0.75f, clip.MoveKey(arm, 2, 0.9f, 0.25f), 1e-6f, "A key moved past its neighbour's gap.");
            Assert.AreEqual(0.5f, clip.MoveKey(arm, 2, 0.1f, 0.25f), 1e-6f, "A key moved before its neighbour's gap.");
            Assert.IsTrue(clip.RemoveKey(arm, 1));
            Assert.IsTrue(clip.RemoveKey(arm, 1));
            Assert.IsFalse(clip.RemoveKey(arm, 0), "A clip was left with one key.");
            Assert.AreEqual(2, arm.Keys.Count);

            ActionClip copy = clip.Clone();
            copy.Arm.Keys[0].Hand = Vector3.one;
            Assert.AreEqual(Vector3.zero, clip.Arm.Keys[0].Hand, "A clone shares its keys with the original.");
        }

        [Test]
        public void Arc_GivesBackThePoint_AndSwingsOnTheSphere()
        {
            Vector3 pivot = new(0.2f, 0.1f, 0f);
            Vector3 reach = Vector3.forward;
            Vector3[] points = { new(0.3f, -0.2f, 0.1f), new(0.2f, 0.1f, 0.5f), new(-0.1f, 0.4f, 0.2f) };
            foreach (Vector3 point in points)
            {
                ActionClipArc.Encode(point, pivot, reach, out Quaternion turn, out float distance);
                Assert.Less(Vector3.Distance(point, ActionClipArc.Decode(turn, distance, pivot, reach)), 1e-4f);
            }

            ActionClipArc.Encode(pivot + (Vector3.down * 0.5f), pivot, reach, out Quaternion down, out float length);
            ActionClipArc.Encode(pivot + (Vector3.forward * 0.5f), pivot, reach, out Quaternion forward, out _);
            Vector3 halfway = ActionClipArc.Decode(Quaternion.Slerp(down, forward, 0.5f), length, pivot, reach);
            Assert.AreEqual(0.5f, Vector3.Distance(halfway, pivot), 1e-4f, "Halfway between two keys left the arm's sphere.");
        }

        [Test]
        public void Library_PlaysAClipOnlyWithTwoKeys_AndDropsItByName()
        {
            HumanoidActionLibrary library = ScriptableObject.CreateInstance<HumanoidActionLibrary>();
            try
            {
                library.SetClip(new ActionClip("Punch", new[] { new ActionClipArm(false, Array.Empty<string>(), new[] { Key(0f) }, Vector3.zero, Vector3.forward) }));
                Assert.IsFalse(library.TryGetClip("Punch", out _), "A clip with one key would play.");
                library.SetClip(new ActionClip("Punch", new[] { new ActionClipArm(false, Array.Empty<string>(), new[] { Key(0f), Key(1f) }, Vector3.zero, Vector3.forward) }));
                Assert.IsTrue(library.TryGetClip("Punch", out ActionClip clip));
                Assert.AreEqual(1, library.Clips.Count, "Setting a clip by the same name added a second.");
                Assert.IsTrue(library.RemoveClip(clip.Name));
                Assert.IsFalse(library.TryGetClip("Punch", out _));
            }
            finally
            {
                Object.DestroyImmediate(library);
            }
        }

        [Test]
        public void Convert_GivesTheClipTheTakesTiming_AndTheTorsoOnItsKeys()
        {
            ProceduralRig rig = MakeRig();
            HumanoidAction take = Punch();
            ActionClip clip = ActionClipConversion.Convert(rig, take);
            Assert.IsTrue(clip.HasTiming);
            Assert.AreEqual(take.Length, clip.Length, 1e-5f);
            Assert.AreEqual(take.Marks.Count, clip.Marks.Count);
            Assert.GreaterOrEqual(clip.Arm.IndexOf(rig.Spine.name), 0, "The keys do not hold the spine.");
            Assert.GreaterOrEqual(clip.Arm.IndexOf(rig.Chest.name), 0, "The keys do not hold the chest.");
            Assert.AreSame(clip.Timed(take), clip.Timed(take), "The timed take was made again with no change.");
        }

        [Test]
        public void Retime_SpeedsUpOnlyTheStretch_AndTheTakeFollows()
        {
            ActionClip clip = TimedClip(out HumanoidAction take);
            float strike = clip.Marks[0].Time;
            clip.Retime(0.2f, 0.4f, 0.5f);

            Assert.AreEqual(0.1f, clip.Arm.Keys[1].Time, 1e-5f, "A key before the stretch moved.");
            Assert.AreEqual(0.3f, clip.Arm.Keys[3].Time, 1e-5f, "The stretch's end key did not close up.");
            Assert.AreEqual(0.25f, clip.Arm.Keys[2].Time, 1e-5f, "A key inside the stretch did not close up.");
            Assert.AreEqual(0.9f, clip.Length, 1e-5f, "The clip did not shorten by the stretch's saving.");
            Assert.AreEqual(ActionClip.Stretch(strike, 0.2f, 0.4f, 0.5f), clip.Marks[0].Time, 1e-5f);
            Assert.AreEqual(0.4f, clip.TakeTime(0.3f), 1e-5f, "The take is not at its own 0.4 s where the stretch ends.");
            Assert.AreEqual(0.6f, clip.TakeTime(0.5f), 1e-5f, "The take after the stretch is not shifted by its saving.");
            HumanoidAction timed = clip.Timed(take);
            Assert.AreEqual(clip.Length, timed.Length, 1e-5f);
            Assert.AreEqual(0.3f, timed.Keys[4].Time, 1e-5f, "The take's key at 0.4 s did not move to 0.3 s.");

            clip.Retime(0.2f, 0.3f, 2f);
            Assert.AreEqual(1f, clip.Length, 1e-5f, "Twice the time back did not undo the stretch.");
            Assert.AreEqual(0.4f, clip.Arm.Keys[3].Time, 1e-5f);
        }

        [Test]
        public void Easing_HoldsAndSnaps_WithoutLeavingTheKeys()
        {
            foreach (ActionClipEase ease in Enum.GetValues(typeof(ActionClipEase)))
            {
                Assert.AreEqual(0f, ActionClipEasing.Apply(ease, 0f), 1e-6f, ease.ToString());
                Assert.AreEqual(1f, ActionClipEasing.Apply(ease, 1f), 1e-6f, ease.ToString());
            }

            Assert.AreEqual(0f, ActionClipEasing.Apply(ActionClipEase.Hold, 0.9f), "A held key moved before the next.");
            Assert.Less(ActionClipEasing.Apply(ActionClipEase.SpeedUp, 0.5f), 0.5f, "Speeding up was not slow first.");
            Assert.Greater(ActionClipEasing.Apply(ActionClipEase.SlowDown, 0.5f), 0.5f, "Slowing down was not fast first.");

            ProceduralRig rig = MakeRig();
            ActionClip clip = ActionClipConversion.Convert(rig, Punch());
            PreparedClip smooth = PreparedClip.Prepare(rig, Array.Empty<Transform>(), clip, false);
            ActionClipKey first = clip.Arm.Keys[0];
            float between = (first.Time + clip.Arm.Keys[1].Time) * 0.5f;
            smooth.Sample(0, between, out Vector3 smoothHand, out _);
            first.Ease = ActionClipEase.Hold;
            clip.Touch();
            PreparedClip held = PreparedClip.Prepare(rig, Array.Empty<Transform>(), clip, false);
            held.Sample(0, between, out Vector3 heldHand, out _);
            Assert.Less(Vector3.Distance(heldHand, first.Hand), 1e-3f, "A held key's wrist left it before the next key.");
            Assert.Greater(Vector3.Distance(smoothHand, first.Hand), 1e-3f, "The smooth wrist never left the first key.");
        }

        [Test]
        public void SpeedCurve_RunsTheClockFasterOrSlower_AndFollowsAStretch()
        {
            ActionClip clip = TimedClip(out _);
            Assert.AreEqual(1f, clip.SpeedAt(0.5f), "A clip with no curve does not play at its own speed.");
            Assert.AreEqual(1f, clip.PlayedLength(1f), 1e-4f);

            clip.AddSpeedPoint(0.6f, 0.5f);
            int first = clip.AddSpeedPoint(0.2f, 2f);
            Assert.AreEqual(0, first, "The points are not kept in time order.");
            Assert.AreEqual(2f, clip.SpeedAt(0f), 1e-5f, "The curve is not flat before its first point.");
            Assert.AreEqual(1.25f, clip.SpeedAt(0.4f), 1e-5f, "The curve is not straight between its points.");
            Assert.AreEqual(0.5f, clip.SpeedAt(1f), 1e-5f, "The curve is not flat after its last point.");
            clip.SetSpeedPoint(1, 0.6f, 100f);
            Assert.AreEqual(ActionClip.MaxSpeed, clip.Speed[1].y, "A point went past the fastest speed.");

            clip.ClearSpeed();
            clip.AddSpeedPoint(0f, 2f);
            Assert.AreEqual(0.5f, clip.PlayedLength(1f), 1e-3f, "Twice the speed all through did not halve the time.");

            clip.AddSpeedPoint(0.4f, 2f);
            clip.Retime(0.2f, 0.4f, 0.5f);
            Assert.AreEqual(0.3f, clip.Speed[1].x, 1e-5f, "A curve point did not move with the stretch.");

            ActionClip copy = clip.Clone();
            Assert.AreEqual(clip.Speed.Count, copy.Speed.Count, "The copy lost the curve.");
        }

        [Test]
        public void Rescale_PlaysTheWholeClipInTheNewLength_KeepingItsShape()
        {
            ActionClip clip = TimedClip(out _);
            clip.AddSpeedPoint(0.6f, 2f);
            clip.Rescale(0.5f);

            Assert.AreEqual(0.5f, clip.Length, 1e-5f, "The clip did not take the new length.");
            Assert.AreEqual(0.15f, clip.Arm.Keys[2].Time, 1e-5f, "A key did not scale with the clip.");
            Assert.AreEqual(0.5f, clip.Arm.Keys[4].Time, 1e-5f, "The last key did not stay at the end.");
            Assert.AreEqual(0.15f, clip.Marks[0].Time, 1e-5f, "The strike did not scale with the clip.");
            Assert.AreEqual(0.05f, clip.BlendInSeconds, 1e-5f, "The blend in did not scale with the clip.");
            Assert.AreEqual(0.3f, clip.Speed[0].x, 1e-5f, "The speed point did not scale with the clip.");
            Assert.AreEqual(0.3f, clip.TakeTime(0.15f), 1e-5f, "The take's body is not at its strike when the clip is.");
            Assert.AreEqual(1f, clip.TakeTime(0.5f), 1e-5f, "The take's body does not end with the clip.");

            clip.Rescale(1f);
            Assert.AreEqual(0.3f, clip.Arm.Keys[2].Time, 1e-5f, "Scaling back did not put the key back.");
        }

        [Test]
        public void CopyFor_PutsTheClipOnAnotherAction_ItsImpactOnThatActionsMark()
        {
            ActionClip punch = TimedClip(out _);
            List<ActionKey> takeKeys = new();
            for (int i = 0; i <= 8; i++)
            {
                takeKeys.Add(new ActionKey { Time = i * 0.1f, Rotations = new[] { Quaternion.identity } });
            }

            HumanoidAction shove = new("Shove", 0.8f, ActionBodyPart.UpperBody, 0.1f, 0.6f, 0.2f, new[] { "hand_r" },
                new[] { new ActionMark(HumanoidAction.ContactMark, 0.4f) }, takeKeys);
            ActionClip copy = punch.CopyFor("Interact Shove", shove);

            Assert.AreEqual("Interact Shove", copy.Name);
            Assert.AreEqual(punch.Length, copy.Length, 1e-5f, "The copy did not keep the clip's length.");
            Assert.AreEqual(1, copy.Marks.Count);
            Assert.AreEqual(HumanoidAction.ContactMark, copy.Marks[0].Name, "The copy did not take the shove's mark.");
            Assert.AreEqual(0.3f, copy.Marks[0].Time, 1e-5f, "The contact is not where the punch's strike was.");
            Assert.AreEqual(0.4f, copy.TakeTime(0.3f), 1e-5f, "The shove's body is not at its contact on the mark.");
            Assert.AreEqual(0.8f, copy.TakeTime(copy.Length), 1e-5f, "The shove's body does not end with the clip.");

            copy.Arm.Keys[1].Hand += Vector3.up;
            Assert.AreNotEqual(copy.Arm.Keys[1].Hand, punch.Arm.Keys[1].Hand, "The copy shares its keys with the punch.");
        }

        /// <summary>A one-bone clip on a made-up take with keys every 0.1 s over 1 s and a strike at 0.3 s.</summary>
        private static ActionClip TimedClip(out HumanoidAction take)
        {
            List<ActionKey> takeKeys = new();
            for (int i = 0; i <= 10; i++)
            {
                takeKeys.Add(new ActionKey { Time = i * 0.1f, Rotations = new[] { Quaternion.identity } });
            }

            take = new HumanoidAction("Test", 1f, ActionBodyPart.UpperBody, 0.1f, 0.8f, 0.2f, new[] { "hand_r" },
                new[] { new ActionMark(HumanoidAction.StrikeMark, 0.3f) }, takeKeys);
            ActionClip clip = new("Test", new[]
            {
                new ActionClipArm(false, new[] { "hand_r" }, new[] { Key(0f), Key(0.1f), Key(0.3f), Key(0.4f), Key(1f) }, Vector3.zero, Vector3.forward),
            });
            clip.TakeTiming(take);
            return clip;
        }

        private static ActionClipKey Key(float time) => new() { Time = time, Rotations = new[] { Quaternion.identity } };

        private ProceduralRig MakeRig()
        {
            _human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            Assert.IsTrue(ProceduralRig.TryCreate(_human.transform, out ProceduralRig rig, out string error), error);
            return rig;
        }

        private static HumanoidAction Punch()
        {
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            Assert.IsNotNull(library);
            Assert.IsTrue(library.TryGet(MeleeSwingAnimation.Punch.StateName, out HumanoidAction punch), "No punch in the action library.");
            return punch;
        }
    }
}
