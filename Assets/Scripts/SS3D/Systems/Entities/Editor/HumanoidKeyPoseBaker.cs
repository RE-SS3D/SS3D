using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Bakes the SS3D-Art stance takes into <see cref="HumanoidKeyPoseLibrary"/> data for the procedural animator.
    /// Static, no menu (editor-tooling tier B): call <see cref="BakeStances"/> from code after re-importing the source.
    /// Each take is sampled on its own model; the pose keeps local bone rotations (the source shares the Human's
    /// bone frames) and the hips pose relative to the model root, which absorbs the source's root frame and units.
    /// </summary>
    public static class HumanoidKeyPoseBaker
    {
        public const string StancesSourcePath = "Assets/Art/Animations/Characters/Humanoid/Stances/HumanStancesDef.fbx";
        public const string LibraryPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanKeyPoses.asset";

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

            library.SetPoses(poses);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssetIfDirty(library);
            return library;
        }

        private static HumanoidKeyPose Capture(string poseName, Transform root)
        {
            Transform hips = FindDeep(root, HumanoidBoneNames.Hips);
            if (hips == null)
            {
                throw new System.InvalidOperationException($"Pose '{poseName}' has no '{HumanoidBoneNames.Hips}' bone.");
            }

            List<string> names = new();
            List<Quaternion> rotations = new();
            foreach (Transform bone in hips.GetComponentsInChildren<Transform>(true))
            {
                names.Add(bone.name);
                rotations.Add(bone.localRotation);
            }

            // Root space without the root's scale (the source imports in centimetres under a 100× root).
            Quaternion inverseRoot = Quaternion.Inverse(root.rotation);
            Vector3 hipsPosition = inverseRoot * (hips.position - root.position);
            Quaternion hipsRotation = inverseRoot * hips.rotation;
            return new HumanoidKeyPose(poseName, hipsPosition, hipsRotation, names.ToArray(), rotations.ToArray());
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
