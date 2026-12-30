using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Bakes the SS3D-Art stance takes into <see cref="HumanoidKeyPoseLibrary"/> data for the procedural animator
    /// (replacing those poses only; the viewer's captured combat stances stay).
    /// Static, no menu (editor-tooling tier B): call <see cref="BakeStances"/> from code after re-importing the source.
    /// Each take is sampled on its own model; the pose keeps local bone rotations (the source shares the Human's
    /// bone frames) and the hips pose relative to the model root, which absorbs the source's root frame and units.
    /// </summary>
    public static class HumanoidKeyPoseBaker
    {
        public const string StancesSourcePath = "Assets/Art/Animations/Characters/Humanoid/Stances/HumanStancesDef.fbx";
        public const string LibraryPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanKeyPoses.asset";

        /// <summary>The hand-keyed walking set (Probably Not): an in-place walk cycle and its start and stop.</summary>
        public const string WalkSourcePath = "Assets/Art/Animations/Probably Not/Locomotion/HumanWalkingSetDef.fbx";
        public const string WalkTake = "WalkNorth";
        /// <summary>The hand-keyed running set (Probably Not): an in-place run cycle.</summary>
        public const string RunSourcePath = "Assets/Art/Animations/Probably Not/Locomotion/HumanRunningSetDef.fbx";
        public const string RunTake = "RunNorth";
        /// <summary>The Human model, whose avatar the walking set's import copies: its model has none of its own.</summary>
        public const string AvatarSourcePath = "Assets/Art/Models/Entities/Humanoids/Human/Human.fbx";
        public const string ActionLibraryPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanActions.asset";

        /// <summary>How far above its lowest a cycle's foot still counts as planted, metres.</summary>
        private const float PlantedHeight = 0.02f;

        /// <summary>The punch blends in and out over the swings' transition times (their captures' 0.1 and 0.15 s).</summary>
        private const float PunchBlendInSeconds = 0.1f;
        private const float PunchBlendOutSeconds = 0.15f;

        /// <summary>The still lying pose is one key held: any length does.</summary>
        private const float StillLoopSeconds = 1f;

        /// <summary>Samples every take in <see cref="StancesSourcePath"/> at its first frame and writes the library.</summary>
        public static HumanoidKeyPoseLibrary BakeStances()
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(StancesSourcePath);
            if (model == null)
            {
                throw new System.InvalidOperationException($"No model at {StancesSourcePath}.");
            }

            List<HumanoidKeyPose> poses = new();
            GameObject instance = Object.Instantiate(model);
            try
            {
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(StancesSourcePath))
                {
                    if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                    {
                        clip.SampleAnimation(instance, 0f);
                        HumanoidKeyPose pose = Capture(clip.name, instance.transform);
                        poses.Add(clip.name == HumanoidKeyPoseLibrary.IdlePose ? FeetAhead(pose) : pose);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }

            poses.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            HumanoidKeyPoseLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<HumanoidKeyPoseLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            // Only the baked poses are replaced: the viewer's captures of the twin's combat stances stay.
            foreach (HumanoidKeyPose pose in poses)
            {
                library.SetPose(pose);
            }

            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssetIfDirty(library);
            return library;
        }

        /// <summary>The hand-keyed walk, as the Peaceful walk mixes it in (<see cref="ProceduralBodySettings.WalkCycleWeight"/>).</summary>
        public static HumanoidAction BakeWalkCycle(string actionName = "Walk Cycle") => BakeCycle(WalkSourcePath, WalkTake, actionName);

        /// <summary>The hand-keyed run, as the Peaceful run mixes it in (<see cref="ProceduralBodySettings.RunCycleWeight"/>).</summary>
        public static HumanoidAction BakeRunCycle(string actionName = "Run Cycle") => BakeCycle(RunSourcePath, RunTake, actionName);

        /// <summary>
        /// Bakes one stride of an in-place walk or run (<paramref name="take"/> of <paramref name="sourcePath"/>) into
        /// <see cref="ActionLibraryPath"/> as <paramref name="actionName"/>: a key per frame (the last frame repeats the first),
        /// the hips centred over where the planted foot is on average, and marks where the left foot lifts and lands, which the
        /// procedural walk and run line up with the gait. Replaces only that action.
        /// </summary>
        public static HumanoidAction BakeCycle(string sourcePath, string take, string actionName)
        {
            SampledTake sampled = SampleTake(sourcePath, take, actionName, 0, -1, HumanoidBoneNames.FootLeft, HumanoidBoneNames.FootRight, HumanoidBoneNames.Hips);
            List<HumanoidKeyPose> poses = sampled.Poses;
            Vector3[] leftFeet = sampled.Bones[0];
            Vector3[] rightFeet = sampled.Bones[1];
            Vector3[] hips = sampled.Bones[2];

            // The cycle is in place, its planted feet centred a little off its root; the gait centres its steps on the root, as
            // the standing pose stands over it.
            Vector3 feetCentre = PlantedCentre(leftFeet, rightFeet);
            for (int i = 0; i < poses.Count; i++)
            {
                poses[i] = Shifted(poses[i], -feetCentre);
            }

            int lift = 0;
            int land = 0;
            for (int i = 1; i < poses.Count; i++)
            {
                float ahead = leftFeet[i].z - hips[i].z;
                lift = ahead < leftFeet[lift].z - hips[lift].z ? i : lift;
                land = ahead > leftFeet[land].z - hips[land].z ? i : land;
            }

            List<float> times = sampled.Times;
            ActionMark[] marks = { new(HumanoidAction.LeftLiftMark, times[lift]), new(HumanoidAction.LeftLandMark, times[land]) };
            float length = sampled.Clip.length;
            return SaveAction(HumanoidAction.FromPoses(actionName, length, ActionBodyPart.Loop, 0f, length, 0f, marks, times, poses));
        }

        /// <summary>
        /// Bakes the unarmed punch (<see cref="MeleeSwingAnimation.Punch"/>, a right jab) into <see cref="ActionLibraryPath"/>:
        /// an upper-body action with a key per frame, the strike marked where the arm is out, blending out from
        /// <see cref="MeleeSwingAnimation.PunchRestFrame"/>. The procedural body mirrors it for the left hand. Replaces only that
        /// action.
        /// </summary>
        public static HumanoidAction BakePunch()
        {
            MeleeSwingAnimation.Swing punch = MeleeSwingAnimation.Punch;
            SampledTake sampled = SampleTake("Assets/Art/Animations/" + punch.File, punch.ClipName, punch.StateName, punch.FirstFrame, punch.LastFrame);
            float rest = (MeleeSwingAnimation.PunchRestFrame - punch.FirstFrame) / MeleeSwingAnimation.ClipFps;
            ActionMark[] marks = { new(HumanoidAction.StrikeMark, punch.StrikeSeconds) };
            return SaveAction(HumanoidAction.FromPoses(punch.StateName, punch.LengthSeconds, ActionBodyPart.UpperBody, PunchBlendInSeconds, rest,
                PunchBlendOutSeconds, marks, sampled.Times, sampled.Poses));
        }

        /// <summary>
        /// Bakes the two lying loops of a Downed body from the hand-keyed prone set (<see cref="DownedAnimation"/>) into
        /// <see cref="ActionLibraryPath"/>: the still pose as one key, and the crawl with a key per frame, timed so that at
        /// <paramref name="crawlSpeed"/> (the game's, <see cref="ProceduralBodySettings.CrawlSpeed"/>) the body covers what its hands
        /// pull it and a planted hand stays where it is. Replaces only those actions.
        /// </summary>
        public static (HumanoidAction Still, HumanoidAction Crawl) BakeDowned(float crawlSpeed)
        {
            DownedAnimation.Clip still = DownedAnimation.Still;
            SampledTake lying = SampleTake("Assets/Art/Animations/" + still.File, still.ClipName, FloorTimeline.DownedStillActionName, 0, 0);
            HumanoidAction stillAction = SaveAction(HumanoidAction.FromPoses(FloorTimeline.DownedStillActionName, StillLoopSeconds,
                ActionBodyPart.Loop, 0f, StillLoopSeconds, 0f, null, lying.Times, lying.Poses));

            DownedAnimation.Clip crawl = DownedAnimation.Crawl;
            SampledTake crawling = SampleTake("Assets/Art/Animations/" + crawl.File, crawl.ClipName, FloorTimeline.DownedCrawlActionName, 0, -1,
                HumanoidBoneNames.HandLeft, HumanoidBoneNames.HandRight);
            float length = (Pull(crawling.Bones[0]) + Pull(crawling.Bones[1])) / crawlSpeed;
            float slower = length / crawling.Clip.length;
            List<float> times = crawling.Times.ConvertAll(time => time * slower);
            HumanoidAction crawlAction = SaveAction(HumanoidAction.FromPoses(FloorTimeline.DownedCrawlActionName, length, ActionBodyPart.Loop,
                0f, length, 0f, null, times, crawling.Poses));
            return (stillAction, crawlAction);
        }

        /// <summary>How far a hand pulls the body in one crawl cycle: from its furthest ahead to its furthest back, metres.</summary>
        private static float Pull(Vector3[] hand)
        {
            float ahead = float.MinValue;
            float back = float.MaxValue;
            foreach (Vector3 at in hand)
            {
                ahead = Mathf.Max(ahead, at.z);
                back = Mathf.Min(back, at.z);
            }

            return ahead - back;
        }

        /// <summary>A take sampled a frame at a time: each key's pose and time, and where each tracked bone was, root space.</summary>
        private readonly struct SampledTake
        {
            public readonly AnimationClip Clip;
            public readonly List<float> Times;
            public readonly List<HumanoidKeyPose> Poses;
            public readonly Vector3[][] Bones;

            public SampledTake(AnimationClip clip, List<float> times, List<HumanoidKeyPose> poses, Vector3[][] bones)
            {
                Clip = clip;
                Times = times;
                Poses = poses;
                Bones = bones;
            }
        }

        /// <summary>
        /// Samples <paramref name="take"/> of <paramref name="sourcePath"/> on its model, a key per frame from
        /// <paramref name="firstFrame"/> to <paramref name="lastFrame"/> inclusive (-1: the whole take but its last frame, which a
        /// loop repeats from its first), each key named after <paramref name="actionName"/>, timed from the first.
        /// </summary>
        private static SampledTake SampleTake(string sourcePath, string take, string actionName, int firstFrame, int lastFrame, params string[] trackedBones)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            AnimationClip clip = LoadAsset<AnimationClip>(sourcePath, take);
            Avatar avatar = LoadAsset<Avatar>(AvatarSourcePath, null);
            if (model == null || clip == null || avatar == null)
            {
                throw new System.InvalidOperationException($"Need the model and the '{take}' take at {sourcePath} and an avatar at {AvatarSourcePath}.");
            }

            float frameRate = clip.frameRate;
            int frames = lastFrame < 0 ? Mathf.Max(2, Mathf.RoundToInt(clip.length * frameRate)) : lastFrame - firstFrame + 1;
            List<HumanoidKeyPose> poses = new();
            List<float> times = new();
            Vector3[][] bones = new Vector3[trackedBones.Length][];
            for (int t = 0; t < bones.Length; t++)
            {
                bones[t] = new Vector3[frames];
            }

            GameObject instance = Object.Instantiate(model);
            instance.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                // A humanoid take poses the bones only through an Animator with the avatar it was authored on.
                if (!instance.TryGetComponent(out Animator animator))
                {
                    animator = instance.AddComponent<Animator>();
                }

                animator.avatar = avatar;
                Transform root = instance.transform;
                Transform hips = FindDeep(root, HumanoidBoneNames.Hips);
                Transform[] tracked = new Transform[trackedBones.Length];
                for (int t = 0; t < tracked.Length; t++)
                {
                    tracked[t] = FindDeep(root, trackedBones[t]);
                }

                if (hips == null || System.Array.IndexOf(tracked, null) >= 0)
                {
                    throw new System.InvalidOperationException($"{sourcePath} lacks the hips or a bone of {string.Join(", ", trackedBones)}.");
                }

                Quaternion inverseRoot = Quaternion.Inverse(root.rotation);
                for (int i = 0; i < frames; i++)
                {
                    float time = lastFrame < 0 ? clip.length * i / frames : i / frameRate;
                    clip.SampleAnimation(instance, (firstFrame / frameRate) + time);
                    poses.Add(HumanoidKeyPose.Capture($"{actionName}@{time:F3}", root, hips));
                    times.Add(time);
                    for (int t = 0; t < tracked.Length; t++)
                    {
                        bones[t][i] = inverseRoot * (tracked[t].position - root.position);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }

            return new SampledTake(clip, times, poses, bones);
        }

        /// <summary>Puts <paramref name="action"/> in <see cref="ActionLibraryPath"/> in place of any of its name, and saves it.</summary>
        private static HumanoidAction SaveAction(HumanoidAction action)
        {
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionLibraryPath);
            if (library == null)
            {
                throw new System.InvalidOperationException($"No action library at {ActionLibraryPath}.");
            }

            library.SetAction(action);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssetIfDirty(library);
            return action;
        }

        /// <summary>
        /// Where the feet stand on average, on the floor: each foot counts while it is within <see cref="PlantedHeight"/> of its
        /// lowest. An average of both feet throughout would be pulled back by a swinging foot kicked up behind (a run's).
        /// </summary>
        private static Vector3 PlantedCentre(Vector3[] leftFeet, Vector3[] rightFeet)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (Vector3[] feet in new Vector3[][] { leftFeet, rightFeet })
            {
                float lowest = float.MaxValue;
                foreach (Vector3 foot in feet)
                {
                    lowest = Mathf.Min(lowest, foot.y);
                }

                foreach (Vector3 foot in feet)
                {
                    if (foot.y <= lowest + PlantedHeight)
                    {
                        sum += foot;
                        count++;
                    }
                }
            }

            Vector3 centre = sum / Mathf.Max(1, count);
            centre.y = 0f;
            return centre;
        }

        /// <summary>The first asset of type <typeparamref name="T"/> at <paramref name="path"/>, by name when one is given.</summary>
        private static T LoadAsset<T>(string path, string assetName)
            where T : Object
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is T typed && (assetName == null || typed.name == assetName))
                {
                    return typed;
                }
            }

            return null;
        }

        /// <summary>The same pose with its hips moved by <paramref name="offset"/>, root space.</summary>
        private static HumanoidKeyPose Shifted(HumanoidKeyPose pose, Vector3 offset)
        {
            string[] names = new string[pose.BoneCount];
            Quaternion[] rotations = new Quaternion[pose.BoneCount];
            for (int b = 0; b < names.Length; b++)
            {
                names[b] = pose.GetBoneName(b);
                rotations[b] = pose.GetLocalRotation(b);
            }

            return new HumanoidKeyPose(pose.Name, pose.HipsPosition + offset, pose.HipsRotation, names, rotations);
        }

        /// <summary>
        /// The same pose with both feet pointing straight ahead. The source stands with its right foot turned out 25 degrees,
        /// and a body walks and runs on the feet of the stance it stands in, so that foot pointed aside in every step. Each leg
        /// turns about the line from its hip to its ankle: the ankle stays where it was and the knee goes with the foot.
        /// </summary>
        private static HumanoidKeyPose FeetAhead(HumanoidKeyPose pose)
        {
            GameObject human = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AvatarSourcePath));
            try
            {
                human.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                if (!ProceduralRig.TryCreate(human.transform, out ProceduralRig rig, out string error))
                {
                    throw new System.InvalidOperationException(error);
                }

                // At rest both feet point straight ahead.
                Quaternion restLeft = rig.LegLeft.End.rotation;
                Quaternion restRight = rig.LegRight.End.rotation;
                rig.ApplyPose(pose);
                TurnFootAhead(rig.LegLeft, restLeft);
                TurnFootAhead(rig.LegRight, restRight);

                string[] names = new string[pose.BoneCount];
                Quaternion[] rotations = new Quaternion[pose.BoneCount];
                for (int b = 0; b < names.Length; b++)
                {
                    names[b] = pose.GetBoneName(b);
                    rotations[b] = pose.GetLocalRotation(b);
                }

                foreach (Transform bone in new Transform[] { rig.LegLeft.Upper, rig.LegLeft.End, rig.LegRight.Upper, rig.LegRight.End })
                {
                    rotations[System.Array.IndexOf(names, bone.name)] = bone.localRotation;
                }

                return new HumanoidKeyPose(pose.Name, pose.HipsPosition, pose.HipsRotation, names, rotations);
            }
            finally
            {
                Object.DestroyImmediate(human);
            }
        }

        private static void TurnFootAhead(TwoBoneChain leg, Quaternion rest)
        {
            Vector3 ahead = leg.End.rotation * Quaternion.Inverse(rest) * Vector3.forward;
            float turnedOut = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
            Quaternion foot = Quaternion.AngleAxis(-turnedOut, Vector3.up) * leg.End.rotation;
            leg.Upper.rotation = Quaternion.AngleAxis(-turnedOut, leg.Upper.position - leg.End.position) * leg.Upper.rotation;
            leg.End.rotation = foot;
        }

        private static HumanoidKeyPose Capture(string poseName, Transform root)
        {
            Transform hips = FindDeep(root, HumanoidBoneNames.Hips);
            if (hips == null)
            {
                throw new System.InvalidOperationException($"Pose '{poseName}' has no '{HumanoidBoneNames.Hips}' bone.");
            }

            // Root space without the root's scale (the source imports in centimetres under a 100x root).
            return HumanoidKeyPose.Capture(poseName, root, hips);
        }

        private static Transform FindDeep(Transform parent, string childName)
        {
            if (parent.name == childName)
            {
                return parent;
            }

            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindDeep(parent.GetChild(i), childName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
