using System;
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
