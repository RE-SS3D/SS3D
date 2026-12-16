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
    /// left hand plays the right hand's clip mirrored, key edits keep each track's keys in order (one at a time or a picked set
    /// moved, scaled and deleted together), each key's timing curve is the cubic Bezier its preset names or its own handles, and
    /// clips kept as whole-arm keys before tracks read into tracks and play as they did.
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
            Assert.Less(Path(clip).Keys.Count, take.Keys.Count, "The conversion kept every key of the take.");
            Assert.IsTrue(take.TryGetMark(HumanoidAction.StrikeMark, out float strike));
            Assert.IsTrue(Path(clip).Keys.Exists(key => Mathf.Abs(key.Time - strike) < 1e-3f), "The strike is not a key.");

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
        public void TrackKeys_StayInOrder_KeepOne_AndMoveNoFurtherThanTheirNeighbours()
        {
            ActionClipArm arm = Arm(0f, 0.5f, 1f);
            ActionClip clip = new("Test", new[] { arm });
            ActionClipTrack path = arm.Track(ActionClipChannel.Path);
            int version = clip.Version;

            Assert.AreEqual(1, clip.InsertKey(path, new ActionClipKey { Time = 0.25f }));
            Assert.Greater(clip.Version, version, "An edit did not change the version.");
            Assert.AreEqual(0.75f, clip.MoveKey(path, 2, 0.9f, 0.25f), 1e-6f, "A key moved past its neighbour's gap.");
            Assert.AreEqual(0.5f, clip.MoveKey(path, 2, 0.1f, 0.25f), 1e-6f, "A key moved before its neighbour's gap.");
            Assert.IsTrue(clip.RemoveKey(path, 1));
            Assert.IsTrue(clip.RemoveKey(path, 1));
            Assert.IsTrue(clip.RemoveKey(path, 1));
            Assert.IsFalse(clip.RemoveKey(path, 0), "A track was left with no key.");
            Assert.AreEqual(1, path.Keys.Count);
            Assert.AreEqual(3, arm.Track(ActionClipChannel.Hand).Keys.Count, "Editing the path's keys changed the hand's.");

            ActionClip copy = clip.Clone();
            Path(copy).Keys[0].Point = Vector3.one;
            Assert.AreEqual(Vector3.zero, Path(clip).Keys[0].Point, "A clone shares its keys with the original.");
        }

        [Test]
        public void KeyNearerItsNeighbourThanTheGap_StaysOrMovesAway_NeverJumps()
        {
            ActionClipArm arm = Arm(0f, 0.5f, 0.6f, 1f);
            ActionClip clip = new("Test", new[] { arm });
            ActionClipTrack path = arm.Track(ActionClipChannel.Path);
            Assert.AreEqual(0.6f, clip.MoveKey(path, 2, 0.55f, 0.25f), 1e-6f, "A key too near its neighbour jumped instead of staying.");
            Assert.AreEqual(0.6f, clip.MoveKeysAt(arm, 0.6f, 0.55f, 0.25f, 0.01f), 1e-6f, "Keys too near the one before moved toward it.");
            Assert.AreEqual(0.75f, clip.MoveKeysAt(arm, 0.6f, 0.9f, 0.25f, 0.01f), 1e-6f, "Keys could not move away from a near neighbour.");
        }

        [Test]
        public void KeysAtAMoment_MoveAndGoTogether_ButEachTrackKeepsOne()
        {
            ActionClipArm arm = Arm(0f, 0.5f, 1f);
            ActionClip clip = new("Test", new[] { arm });
            Assert.AreEqual(0.75f, clip.MoveKeysAt(arm, 0.5f, 0.9f, 0.25f, 0.01f), 1e-6f, "The keys moved past their neighbours' gap.");
            foreach (ActionClipTrack track in arm.Tracks)
            {
                Assert.AreEqual(0.75f, track.Keys[1].Time, 1e-6f, $"{track.Channel}'s key did not move with the others.");
            }

            ActionClipTrack path = arm.Track(ActionClipChannel.Path);
            Assert.IsTrue(clip.RemoveKey(path, 1));
            Assert.AreEqual(0.4f, clip.MoveKeysAt(arm, 0.75f, 0.4f, 0.25f, 0.01f), 1e-6f);
            Assert.AreEqual(1f, path.Keys[1].Time, 1e-6f, "The path's key moved though it had none there.");
            Assert.AreEqual(arm.Tracks.Count - 1, clip.RemoveKeysAt(arm, 0.4f, 0.01f));
            Assert.AreEqual(new List<float> { 0f, 1f }, arm.KeyTimes(0.01f));
        }

        [Test]
        public void PickedKeys_MoveAndScaleTogether_AsFarAsTheKeysLeftOutLetThem()
        {
            ActionClipArm arm = Arm(0f, 0.3f, 0.5f, 1f);
            ActionClip clip = new("Test", new[] { arm });
            ActionClipTrack path = arm.Track(ActionClipChannel.Path);
            ActionClipTrack hand = arm.Track(ActionClipChannel.Hand);
            Dictionary<int, float> from = new()
            {
                [path.Keys[1].Id] = 0.3f, [path.Keys[2].Id] = 0.5f, [hand.Keys[2].Id] = 0.5f,
            };

            Assert.AreEqual(0.4f, clip.MoveKeys(from, 0.6f, 0.1f), 1e-5f, "The keys moved past a gap before the keys left out.");
            Assert.AreEqual(0.7f, path.Keys[1].Time, 1e-5f, "The path's picked keys did not move together.");
            Assert.AreEqual(0.9f, path.Keys[2].Time, 1e-5f);
            Assert.AreEqual(0.9f, hand.Keys[2].Time, 1e-5f, "The hand's picked key did not move with the path's.");
            Assert.AreEqual(0.3f, hand.Keys[1].Time, 1e-5f, "A key left out moved.");
            Assert.AreEqual(-0.1f, clip.MoveKeys(from, -0.5f, 0.1f), 1e-5f, "From where they began, the hand's key left out did not stop them.");
            Assert.AreEqual(0.2f, path.Keys[1].Time, 1e-5f);

            Assert.AreEqual(3f, clip.ScaleKeys(from, 0.3f, 3f, 0.1f), 1e-5f);
            Assert.AreEqual(0.3f, path.Keys[1].Time, 1e-5f, "The key at the pivot moved.");
            Assert.AreEqual(0.9f, path.Keys[2].Time, 1e-5f, "A key did not scale away from the pivot.");
            Assert.AreEqual(0.5f, clip.ScaleKeys(from, 0.3f, 0.1f, 0.1f), 1e-5f, "Scaled down, the picked keys came nearer than a gap.");
            Assert.AreEqual(0.4f, hand.Keys[2].Time, 1e-5f);
            Assert.AreEqual(0.5f, clip.ScaleKeys(from, 0.3f, -2f, 0.1f), 1e-5f, "A scale turned the keys round.");
        }

        [Test]
        public void PickedKeys_GoTogether_ButEachTrackKeepsOne_AndTakeACurve()
        {
            ActionClipArm arm = Arm(0f, 0.5f, 1f);
            ActionClip clip = new("Test", new[] { arm });
            ActionClipTrack path = arm.Track(ActionClipChannel.Path);
            ActionClipTrack hand = arm.Track(ActionClipChannel.Hand);
            HashSet<int> ids = new() { hand.Keys[1].Id };
            foreach (ActionClipKey key in path.Keys)
            {
                ids.Add(key.Id);
            }

            Vector4 handles = new(0.2f, 0.9f, 0.4f, 2f);
            clip.SetEase(ids, ActionClipEase.Custom, handles);
            Assert.AreEqual(ActionClipEase.Custom, hand.Keys[1].Ease);
            Assert.AreEqual(ActionClipEasing.Clamped(handles), path.Keys[0].Handles, "A curve's handles were not kept, inside their bounds.");
            Assert.AreEqual(ActionClipEase.Smooth, hand.Keys[0].Ease, "A key left out took the curve.");
            clip.SetEase(ids, ActionClipEase.Ease, handles);
            Assert.AreEqual(Vector4.zero, path.Keys[0].Handles, "A preset kept a custom curve's handles.");

            Assert.AreEqual(3, clip.RemoveKeys(ids, out int kept));
            Assert.AreEqual(1, kept);
            Assert.AreEqual(1, path.Keys.Count, "A track lost its last key.");
            Assert.AreEqual(new List<float> { 0f, 1f }, new List<float> { hand.Keys[0].Time, hand.Keys[1].Time });
        }

        [Test]
        public void PickedKeys_Merge_IntoOneKeyATrack_TheMotionsValueThere_ALoneKeyMoved()
        {
            ActionClipArm arm = Arm(0f, 0.2f, 0.3f, 0.4f, 1f);
            ActionClip clip = new("Test", new[] { arm });
            ActionClipTrack path = arm.Track(ActionClipChannel.Path);
            ActionClipTrack hand = arm.Track(ActionClipChannel.Hand);
            HashSet<int> ids = new() { path.Keys[1].Id, path.Keys[2].Id, path.Keys[3].Id, hand.Keys[1].Id };
            int keptId = path.Keys[1].Id;
            Vector3 there = new(0.1f, 0.2f, 0.3f);
            ActionClipKey Value(ActionClipTrack track) => new() { Point = there, Rotations = new[] { Quaternion.Euler(0f, 30f, 0f) } };

            Assert.AreEqual(2, clip.MergeKeys(ids, 0.25f, 1f / 30f, Value));
            Assert.AreEqual(new List<float> { 0f, 0.25f, 1f }, path.Keys.ConvertAll(key => key.Time));
            Assert.AreEqual(keptId, path.Keys[1].Id, "The merged key is not the first picked one.");
            Assert.AreEqual(there, path.Keys[1].Point, "Merged keys did not take the motion's value there.");
            Assert.AreEqual(new List<float> { 0f, 0.25f, 0.3f, 0.4f, 1f }, hand.Keys.ConvertAll(key => key.Time),
                "A lone picked key did not go to the merge's moment.");
            Assert.AreEqual(Quaternion.identity, hand.Keys[1].Rotations[0], "A lone picked key took a value not its own.");

            // A key left out at the moment leaves its track as it is.
            HashSet<int> blocked = new() { hand.Keys[0].Id, hand.Keys[3].Id };
            Assert.AreEqual(0, clip.MergeKeys(blocked, 0.3f, 1f / 30f, Value));
            Assert.AreEqual(5, hand.Keys.Count);
        }

        [Test]
        public void Presets_AreBezierCurves_AndAKeysOwnCurvePlaysAsItsPresetWould()
        {
            foreach (ActionClipEase preset in new[] { ActionClipEase.Smooth, ActionClipEase.Ease, ActionClipEase.SpeedUp, ActionClipEase.SlowDown })
            {
                Vector4 handles = ActionClipEasing.HandlesOf(preset);
                for (int i = 0; i <= 20; i++)
                {
                    float u = i / 20f;
                    Assert.AreEqual(ActionClipEasing.Apply(preset, u), ActionClipEasing.Apply(ActionClipEase.Custom, handles, u), 1e-4f, $"{preset} at {u}");
                }

                Assert.AreEqual(preset, ActionClipEasing.PresetOf(handles, 0.01f), "A preset's handles did not read back as it.");
            }

            Vector4 wild = new(1.5f, -1f, -0.5f, 3f);
            Assert.AreEqual(new Vector4(1f, -ActionClipEasing.Overshoot, 0f, 1f + ActionClipEasing.Overshoot), ActionClipEasing.Clamped(wild));
            Assert.AreEqual(ActionClipEase.Custom, ActionClipEasing.PresetOf(wild, 0.01f));
            Vector4 steep = new(0.8f, 0.1f, 0.2f, 0.9f);
            float last = 0f;
            for (int i = 0; i <= 50; i++)
            {
                float value = ActionClipEasing.Apply(ActionClipEase.Custom, steep, i / 50f);
                Assert.GreaterOrEqual(value, last - 1e-5f, "A curve with its handles inside the square went back.");
                last = value;
            }

            Assert.AreEqual(1f, last, 1e-5f, "A custom curve did not reach the next key.");

            ProceduralRig rig = MakeRig();
            ActionClip clip = ActionClipConversion.Convert(rig, Punch());
            ActionClipKey first = Path(clip).Keys[0];
            float between = Mathf.Lerp(first.Time, Path(clip).Keys[1].Time, 0.3f);
            first.Ease = ActionClipEase.Ease;
            clip.Touch();
            PreparedClip.Prepare(rig, Array.Empty<Transform>(), clip, false).Sample(0, between, out Vector3 eased, out _);
            first.Ease = ActionClipEase.Custom;
            first.Handles = ActionClipEasing.HandlesOf(ActionClipEase.Ease);
            clip.Touch();
            PreparedClip.Prepare(rig, Array.Empty<Transform>(), clip, false).Sample(0, between, out Vector3 custom, out _);
            Assert.Less(Vector3.Distance(eased, custom), 1e-4f, "A key's own curve with EASE's handles did not play as EASE.");
            Assert.AreEqual(first.Handles, first.Clone().Handles, "A copied key lost its curve.");
        }

        [Test]
        public void Tracks_FromPoses_PlayAsOneCurveThroughThePoses()
        {
            // A clip's keys were whole-arm poses on one curve before tracks: keyed on every track at the poses' moments, it plays the same.
            ProceduralRig rig = MakeRig();
            HumanoidAction take = Punch();
            List<ActionClipPose> samples = ActionClipConversion.Sample(rig, take, false, true, ActionClipConversion.SampleTimes(take),
                out string[] names, out Vector3 pivot);
            List<ActionClipPose> poses = new();
            foreach (int index in ActionClipConversion.Reduce(take, samples, names, pivot, Vector3.forward))
            {
                poses.Add(samples[index]);
            }

            poses[1].Ease = ActionClipEase.SpeedUp;
            poses[2].Ease = ActionClipEase.Hold;
            ActionClip clip = new("Punch", new[] { ActionClipArm.FromPoses(false, names, poses, pivot, Vector3.forward) });
            PreparedClip prepared = PreparedClip.Prepare(rig, Array.Empty<Transform>(), clip, false);
            Assert.IsNotNull(prepared);

            float[] times = new float[poses.Count];
            HumanoidKeyPose[] hands = new HumanoidKeyPose[poses.Count];
            HumanoidKeyPose[] elbows = new HumanoidKeyPose[poses.Count];
            for (int k = 0; k < poses.Count; k++)
            {
                times[k] = poses[k].Time;
                ActionClipArc.Encode(poses[k].Hand, pivot, Vector3.forward, out Quaternion handTurn, out float handDistance);
                ActionClipArc.Encode(poses[k].Elbow, pivot, Vector3.forward, out Quaternion elbowTurn, out float elbowDistance);
                hands[k] = new HumanoidKeyPose("Old", new Vector3(handDistance, 0f, 0f), handTurn, names, poses[k].Rotations);
                elbows[k] = new HumanoidKeyPose("Old", new Vector3(elbowDistance, 0f, 0f), elbowTurn, Array.Empty<string>(), Array.Empty<Quaternion>());
            }

            ActionCurve oldHands = new(times, hands);
            ActionCurve oldElbows = new(times, elbows);
            Quaternion[] oldRotations = new Quaternion[names.Length];
            for (float time = 0f; time <= take.Length; time += 1f / 60f)
            {
                float eased = OldEased(times, poses, time);
                oldHands.Evaluate(eased, oldRotations, out Vector3 handDistance, out Quaternion handTurn);
                oldElbows.Evaluate(eased, Array.Empty<Quaternion>(), out Vector3 elbowDistance, out Quaternion elbowTurn);
                prepared.Sample(0, time, out Vector3 hand, out Vector3 elbow);
                Assert.Less(Vector3.Distance(hand, ActionClipArc.Decode(handTurn, handDistance.x, pivot, Vector3.forward)), 1e-4f, $"The wrist differs at {time:0.000} s.");
                Assert.Less(Vector3.Distance(elbow, ActionClipArc.Decode(elbowTurn, elbowDistance.x, pivot, Vector3.forward)), 1e-4f, $"The elbow differs at {time:0.000} s.");
                for (int b = 0; b < names.Length; b++)
                {
                    Assert.Less(Quaternion.Angle(oldRotations[b], prepared.Arms[0].Scratch[b]), 0.05f, $"{names[b]} differs at {time:0.000} s.");
                }
            }
        }

        [Test]
        public void Clip_SavedBeforeTracks_ReadsItsKeysIntoTracks()
        {
            const string Old = "{\"_name\":\"Old\",\"_arms\":[{\"_left\":false,\"_boneNames\":[\"hand_r\",\"c_index1_r\",\"spine\"],\"_keys\":["
                + "{\"Time\":0.0,\"Hand\":{\"x\":0.1,\"y\":0.2,\"z\":0.3},\"Elbow\":{\"x\":0.0,\"y\":0.1,\"z\":0.0},\"Rotations\":[{\"x\":0.0,\"y\":0.0,\"z\":0.0,\"w\":1.0},{\"x\":0.0,\"y\":0.0,\"z\":0.38268343,\"w\":0.9238795},{\"x\":0.0,\"y\":0.0,\"z\":0.0,\"w\":1.0}],\"Ease\":4},"
                + "{\"Time\":0.5,\"Hand\":{\"x\":0.2,\"y\":0.2,\"z\":0.3},\"Elbow\":{\"x\":0.0,\"y\":0.1,\"z\":0.0},\"Rotations\":[{\"x\":0.0,\"y\":0.0,\"z\":0.0,\"w\":1.0},{\"x\":0.0,\"y\":0.0,\"z\":0.0,\"w\":1.0},{\"x\":0.0,\"y\":0.0,\"z\":0.0,\"w\":1.0}],\"Ease\":0}"
                + "],\"_pivot\":{\"x\":0.1,\"y\":0.1,\"z\":0.0},\"_reach\":{\"x\":0.0,\"y\":0.0,\"z\":1.0}}]}";
            ActionClip clip = new("Old", null);
            JsonUtility.FromJsonOverwrite(Old, clip);
            ActionClipArm arm = clip.Arm;

            Assert.AreEqual(5, arm.Tracks.Count, "Not a track each for the path, elbow, hand, fingers and torso.");
            Assert.IsTrue(arm.Playable);
            Assert.AreEqual(new Vector3(0.2f, 0.2f, 0.3f), arm.Track(ActionClipChannel.Path).Keys[1].Point);
            ActionClipTrack fingers = arm.Track(ActionClipChannel.Fingers);
            Assert.AreEqual(new[] { 1 }, fingers.Bones, "The fingers' track does not turn the finger.");
            Assert.AreEqual(45f, Quaternion.Angle(Quaternion.identity, fingers.Keys[0].Rotations[0]), 0.01f);
            Assert.AreEqual(ActionClipEase.Hold, fingers.Keys[0].Ease, "The old key's ease was not kept.");
            Assert.AreEqual(new[] { 2 }, arm.Track(ActionClipChannel.Torso).Bones);

            string saved = JsonUtility.ToJson(clip);
            ActionClip again = new("Old", null);
            JsonUtility.FromJsonOverwrite(saved, again);
            Assert.AreEqual(saved, JsonUtility.ToJson(again), "The clip does not read back as it was written.");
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
        public void Library_PlaysAClipOnlyWithAKeyOnEveryTrack_AndDropsItByName()
        {
            HumanoidActionLibrary library = ScriptableObject.CreateInstance<HumanoidActionLibrary>();
            try
            {
                ActionClipTrack[] unkeyed =
                {
                    new(ActionClipChannel.Path, null, new[] { new ActionClipKey() }), new(ActionClipChannel.Elbow, null, null),
                };
                library.SetClip(new ActionClip("Punch", new[] { new ActionClipArm(false, Array.Empty<string>(), unkeyed, Vector3.zero, Vector3.forward) }));
                Assert.IsFalse(library.TryGetClip("Punch", out _), "A clip with a track without keys would play.");
                library.SetClip(new ActionClip("Punch", new[] { Arm(0f) }));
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
        public void Convert_GivesTheClipTheTakesTiming_AndATorsoTrack()
        {
            ProceduralRig rig = MakeRig();
            HumanoidAction take = Punch();
            ActionClip clip = ActionClipConversion.Convert(rig, take);
            Assert.IsTrue(clip.HasTiming);
            Assert.AreEqual(take.Length, clip.Length, 1e-5f);
            Assert.AreEqual(take.Marks.Count, clip.Marks.Count);
            ActionClipTrack torso = clip.Arm.Track(ActionClipChannel.Torso);
            Assert.IsNotNull(torso, "The clip has no torso track.");
            Assert.Contains(clip.Arm.IndexOf(rig.Spine.name), (System.Collections.ICollection)torso.Bones, "The torso's keys do not hold the spine.");
            Assert.Contains(clip.Arm.IndexOf(rig.Chest.name), (System.Collections.ICollection)torso.Bones, "The torso's keys do not hold the chest.");
            Assert.AreSame(clip.Timed(take), clip.Timed(take), "The timed take was made again with no change.");
        }

        [Test]
        public void Retime_SpeedsUpOnlyTheStretch_AndTheTakeFollows()
        {
            ActionClip clip = TimedClip(out HumanoidAction take);
            float strike = clip.Marks[0].Time;
            clip.Retime(0.2f, 0.4f, 0.5f);

            Assert.AreEqual(0.1f, Path(clip).Keys[1].Time, 1e-5f, "A key before the stretch moved.");
            Assert.AreEqual(0.3f, Path(clip).Keys[3].Time, 1e-5f, "The stretch's end key did not close up.");
            Assert.AreEqual(0.25f, Path(clip).Keys[2].Time, 1e-5f, "A key inside the stretch did not close up.");
            Assert.AreEqual(0.9f, clip.Length, 1e-5f, "The clip did not shorten by the stretch's saving.");
            Assert.AreEqual(ActionClip.Stretch(strike, 0.2f, 0.4f, 0.5f), clip.Marks[0].Time, 1e-5f);
            Assert.AreEqual(0.4f, clip.TakeTime(0.3f), 1e-5f, "The take is not at its own 0.4 s where the stretch ends.");
            Assert.AreEqual(0.6f, clip.TakeTime(0.5f), 1e-5f, "The take after the stretch is not shifted by its saving.");
            HumanoidAction timed = clip.Timed(take);
            Assert.AreEqual(clip.Length, timed.Length, 1e-5f);
            Assert.AreEqual(0.3f, timed.Keys[4].Time, 1e-5f, "The take's key at 0.4 s did not move to 0.3 s.");

            clip.Retime(0.2f, 0.3f, 2f);
            Assert.AreEqual(1f, clip.Length, 1e-5f, "Twice the time back did not undo the stretch.");
            Assert.AreEqual(0.4f, Path(clip).Keys[3].Time, 1e-5f);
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
            ActionClipKey first = Path(clip).Keys[0];
            float between = (first.Time + Path(clip).Keys[1].Time) * 0.5f;
            smooth.Sample(0, between, out Vector3 smoothHand, out _);
            first.Ease = ActionClipEase.Hold;
            clip.Touch();
            PreparedClip held = PreparedClip.Prepare(rig, Array.Empty<Transform>(), clip, false);
            held.Sample(0, between, out Vector3 heldHand, out _);
            Assert.Less(Vector3.Distance(heldHand, first.Point), 1e-3f, "A held key's wrist left it before the next key.");
            Assert.Greater(Vector3.Distance(smoothHand, first.Point), 1e-3f, "The smooth wrist never left the first key.");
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
            Assert.AreEqual(ActionClip.MaxSpeed, clip.Speed[1].Speed, "A point went past the fastest speed.");

            clip.ClearSpeed();
            clip.AddSpeedPoint(0f, 2f);
            Assert.AreEqual(0.5f, clip.PlayedLength(1f), 1e-3f, "Twice the speed all through did not halve the time.");

            clip.AddSpeedPoint(0.4f, 2f);
            clip.Retime(0.2f, 0.4f, 0.5f);
            Assert.AreEqual(0.3f, clip.Speed[1].Time, 1e-5f, "A curve point did not move with the stretch.");

            ActionClip copy = clip.Clone();
            Assert.AreEqual(clip.Speed.Count, copy.Speed.Count, "The copy lost the curve.");
        }

        [Test]
        public void SpeedCurve_GoesFromPointToPoint_ByEachPointsCurve()
        {
            ActionClip clip = TimedClip(out _);
            clip.AddSpeedPoint(0.2f, 1f);
            clip.AddSpeedPoint(0.6f, 2f);
            Assert.AreEqual(1.5f, clip.SpeedAt(0.4f), 1e-5f, "A smooth stretch is not straight.");
            clip.SetSpeedEase(0, ActionClipEase.SpeedUp, Vector4.zero);
            Assert.AreEqual(1.25f, clip.SpeedAt(0.4f), 1e-4f, "Speeding up was not slow first.");
            clip.SetSpeedEase(0, ActionClipEase.Hold, Vector4.zero);
            Assert.AreEqual(1f, clip.SpeedAt(0.59f), 1e-5f, "A held point changed speed before the next.");

            clip.SetSpeedEase(0, ActionClipEase.Custom, new Vector4(0.5f, 9f, 0.5f, 9f));
            Assert.LessOrEqual(clip.SpeedAt(0.4f), ActionClip.MaxSpeed, "An overshooting curve went past the fastest speed.");
            int moved = clip.SetSpeedPoint(0, 0.1f, 1f);
            Assert.AreEqual(ActionClipEase.Custom, clip.Speed[moved].Ease, "Moving a point lost its curve.");
            Assert.AreEqual(ActionClipEase.Custom, clip.Clone().Speed[moved].Ease, "The copy lost the point's curve.");
        }

        [Test]
        public void Rescale_PlaysTheWholeClipInTheNewLength_KeepingItsShape()
        {
            ActionClip clip = TimedClip(out _);
            clip.AddSpeedPoint(0.6f, 2f);
            clip.Rescale(0.5f);

            Assert.AreEqual(0.5f, clip.Length, 1e-5f, "The clip did not take the new length.");
            Assert.AreEqual(0.15f, Path(clip).Keys[2].Time, 1e-5f, "A key did not scale with the clip.");
            Assert.AreEqual(0.5f, Path(clip).Keys[4].Time, 1e-5f, "The last key did not stay at the end.");
            Assert.AreEqual(0.15f, clip.Marks[0].Time, 1e-5f, "The strike did not scale with the clip.");
            Assert.AreEqual(0.05f, clip.BlendInSeconds, 1e-5f, "The blend in did not scale with the clip.");
            Assert.AreEqual(0.3f, clip.Speed[0].Time, 1e-5f, "The speed point did not scale with the clip.");
            Assert.AreEqual(0.3f, clip.TakeTime(0.15f), 1e-5f, "The take's body is not at its strike when the clip is.");
            Assert.AreEqual(1f, clip.TakeTime(0.5f), 1e-5f, "The take's body does not end with the clip.");

            clip.Rescale(1f);
            Assert.AreEqual(0.3f, Path(clip).Keys[2].Time, 1e-5f, "Scaling back did not put the key back.");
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

            Path(copy).Keys[1].Point += Vector3.up;
            Assert.AreNotEqual(Path(copy).Keys[1].Point, Path(punch).Keys[1].Point, "The copy shares its keys with the punch.");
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
            ActionClip clip = new("Test", new[] { Arm(0f, 0.1f, 0.3f, 0.4f, 1f) });
            clip.TakeTiming(take);
            return clip;
        }

        /// <summary>A right arm turning only the hand, keyed on every track at <paramref name="times"/>.</summary>
        private static ActionClipArm Arm(params float[] times)
        {
            List<ActionClipPose> poses = new();
            foreach (float time in times)
            {
                poses.Add(new ActionClipPose { Time = time, Rotations = new[] { Quaternion.identity } });
            }

            return ActionClipArm.FromPoses(false, new[] { "hand_r" }, poses, Vector3.zero, Vector3.forward);
        }

        private static ActionClipTrack Path(ActionClip clip) => clip.Arm.Track(ActionClipChannel.Path);

        /// <summary>The time on one curve through <paramref name="poses"/> shown at <paramref name="time"/>, each stretch run by its first pose's ease.</summary>
        private static float OldEased(float[] times, List<ActionClipPose> poses, float time)
        {
            int last = times.Length - 1;
            if (time <= times[0] || time >= times[last])
            {
                return time;
            }

            int i = 0;
            while (i < last - 1 && time >= times[i + 1])
            {
                i++;
            }

            float span = times[i + 1] - times[i];
            return times[i] + (ActionClipEasing.Apply(poses[i].Ease, (time - times[i]) / span) * span);
        }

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
