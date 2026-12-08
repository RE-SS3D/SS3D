using System.Collections.Generic;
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
                        poses.Add(Capture(clip.name, instance.transform));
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
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            AnimationClip clip = LoadAsset<AnimationClip>(sourcePath, take);
            Avatar avatar = LoadAsset<Avatar>(AvatarSourcePath, null);
            if (model == null || clip == null || avatar == null)
            {
                throw new System.InvalidOperationException($"Need the model and the '{take}' take at {sourcePath} and an avatar at {AvatarSourcePath}.");
            }

            int frames = Mathf.Max(2, Mathf.RoundToInt(clip.length * clip.frameRate));
            List<HumanoidKeyPose> poses = new();
            List<float> times = new();
            Vector3[] leftFeet = new Vector3[frames];
            Vector3[] rightFeet = new Vector3[frames];
            float[] leftAhead = new float[frames];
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
                Transform footLeft = FindDeep(root, HumanoidBoneNames.FootLeft);
                Transform footRight = FindDeep(root, HumanoidBoneNames.FootRight);
                if (hips == null || footLeft == null || footRight == null)
                {
                    throw new System.InvalidOperationException($"{sourcePath} has no hips or feet.");
                }

                Quaternion inverseRoot = Quaternion.Inverse(root.rotation);
                for (int i = 0; i < frames; i++)
                {
                    float time = clip.length * i / frames;
                    clip.SampleAnimation(instance, time);
                    poses.Add(HumanoidKeyPose.Capture($"{actionName}@{time:F3}", root, hips));
                    times.Add(time);
                    leftFeet[i] = inverseRoot * (footLeft.position - root.position);
                    rightFeet[i] = inverseRoot * (footRight.position - root.position);
                    leftAhead[i] = (inverseRoot * (footLeft.position - hips.position)).z;
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }

            // The cycle is in place, its planted feet centred a little off its root; the gait centres its steps on the root, as
            // the standing pose stands over it.
            Vector3 feetCentre = PlantedCentre(leftFeet, rightFeet);
            for (int i = 0; i < poses.Count; i++)
            {
                poses[i] = Shifted(poses[i], -feetCentre);
            }

            int lift = 0;
            int land = 0;
            for (int i = 1; i < frames; i++)
            {
                lift = leftAhead[i] < leftAhead[lift] ? i : lift;
                land = leftAhead[i] > leftAhead[land] ? i : land;
            }

            ActionMark[] marks = { new(HumanoidAction.LeftLiftMark, times[lift]), new(HumanoidAction.LeftLandMark, times[land]) };
            HumanoidAction action = HumanoidAction.FromPoses(actionName, clip.length, ActionBodyPart.Loop, 0f, clip.length, 0f, marks, times, poses);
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
