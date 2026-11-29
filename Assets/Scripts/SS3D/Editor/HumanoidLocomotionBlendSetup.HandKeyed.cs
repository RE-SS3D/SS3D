using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace SS3D.Editor
{
    /// <summary>
    /// Hand-keyed locomotion (Eiko's character controller port): the Peaceful idle, walk and run are SS3D's own
    /// keyframed clips, the ones Space Station 3D Deluxe plays, rather than Mixamo motion capture. They are generic
    /// transform clips on the old rig, so the rebuild copies them into <see cref="HandKeyedFolder"/> and bakes the
    /// copies into humanoid muscle curves (<see cref="HumanoidClipBakeUtility.BakeClips"/>). They are in place (no
    /// root motion), so their playback is set from the ground speed each was animated at.
    /// Documents/architecture/systems/entities.md (Hand-keyed animation) indexes every hand-keyed clip.
    /// </summary>
    public static partial class HumanoidLocomotionBlendSetup
    {
        private const string HandKeyedFolder = AnimationsRoot + "/Hand Keyed";
        private const string LegacyHumanClips = "Assets/Content/WorldObjects/Entities/Humanoids/Human";

        public const string HandKeyedIdle = "HandKeyedIdle";
        public const string HandKeyedWalk = "HandKeyedWalk";
        public const string HandKeyedRun = "HandKeyedRun";

        /// <summary>Ground speed (m/s) the baked hand-keyed walk covers (planted foot, measured on the humanoid rig).</summary>
        public const float HandKeyedWalkSpeed = 1.48f;

        /// <summary>Ground speed (m/s) the baked hand-keyed run covers.</summary>
        public const float HandKeyedRunSpeed = 2.84f;

        private static readonly (string Source, string Name)[] HandKeyedLocomotion =
        {
            ("HumanIdle", HandKeyedIdle),
            ("HumanWalk", HandKeyedWalk),
            ("HumanRun", HandKeyedRun),
        };

        /// <summary>
        /// Copies the hand-keyed locomotion clips into <see cref="HandKeyedFolder"/> (once), marks them looping and
        /// bakes them to humanoid. Idempotent: a copy already baked is left alone.
        /// </summary>
        public static void EnsureHandKeyedLocomotion()
        {
            if (!AssetDatabase.IsValidFolder(HandKeyedFolder))
            {
                AssetDatabase.CreateFolder(AnimationsRoot, "Hand Keyed");
            }

            List<string> paths = new();
            foreach ((string source, string name) in HandKeyedLocomotion)
            {
                string path = $"{HandKeyedFolder}/{name}.anim";
                if (AssetDatabase.LoadAssetAtPath<AnimationClip>(path) == null)
                {
                    if (!AssetDatabase.CopyAsset($"{LegacyHumanClips}/{source}.anim", path))
                    {
                        Debug.LogError($"[HumanoidLocomotionBlendSetup] Could not copy {source}.anim to {path}");
                        continue;
                    }

                    AnimationClip copy = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    copy.name = name;
                    AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(copy);
                    settings.loopTime = true;
                    AnimationUtility.SetAnimationClipSettings(copy, settings);
                    EditorUtility.SetDirty(copy);
                    AssetDatabase.SaveAssetIfDirty(copy);
                }

                paths.Add(path);
            }

            int baked = HumanoidClipBakeUtility.BakeClips(paths);
            if (baked > 0)
            {
                Debug.Log($"[HumanoidLocomotionBlendSetup] Baked {baked} hand-keyed clip(s) to humanoid.");
            }

            foreach (string path in paths)
            {
                BakeRootIntoPose(AssetDatabase.LoadAssetAtPath<AnimationClip>(path));
            }
        }

        /// <summary>
        /// Keeps the body's root rotation and position in the pose, as authored. Left out, the Animator pulls the
        /// body's small per-step yaw out as root motion, which the human does not apply, so the whole figure turned
        /// toward the back foot on every step (Eiko's playtest). The Mixamo clips are imported the same way.
        /// </summary>
        private static void BakeRootIntoPose(AnimationClip clip)
        {
            if (clip == null)
            {
                return;
            }

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            if (settings.loopTime && settings.loopBlendOrientation && settings.keepOriginalOrientation
                && settings.loopBlendPositionY && settings.keepOriginalPositionY
                && settings.loopBlendPositionXZ && settings.keepOriginalPositionXZ)
            {
                return;
            }

            settings.loopTime = true;
            settings.loopBlendOrientation = true;
            settings.keepOriginalOrientation = true;
            settings.loopBlendPositionY = true;
            settings.keepOriginalPositionY = true;
            settings.loopBlendPositionXZ = true;
            settings.keepOriginalPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssetIfDirty(clip);
        }

        /// <summary>
        /// The Peaceful tree's hand-keyed walk and run play at the gait's world speed over the speed they were
        /// animated at, so the feet neither slide nor moonwalk (the tree's measured calibration needs root motion).
        /// </summary>
        private static void SetHandKeyedTimeScales(BlendTree tree, float walkSpeed, float runSpeed)
        {
            ChildMotion[] children = tree.children;
            for (int i = 0; i < children.Length; i++)
            {
                string name = children[i].motion != null ? children[i].motion.name : null;
                if (name == HandKeyedWalk)
                {
                    children[i].timeScale = Mathf.Clamp(walkSpeed / HandKeyedWalkSpeed, MinCalibratedTimeScale, MaxCalibratedTimeScale);
                }
                else if (name == HandKeyedRun)
                {
                    children[i].timeScale = Mathf.Clamp(runSpeed / HandKeyedRunSpeed, MinCalibratedTimeScale, MaxCalibratedTimeScale);
                }
            }

            tree.children = children;
            Debug.Log($"[HumanoidLocomotionBlendSetup] Peaceful hand-keyed playback: walk ×{walkSpeed / HandKeyedWalkSpeed:F2}, run ×{runSpeed / HandKeyedRunSpeed:F2}.");
        }

        /// <summary>Peaceful walk and run world speeds (m/s), read from Human.prefab like the combat gaits.</summary>
        private static bool TryReadPeacefulGaitSpeeds(out float walkSpeed, out float runSpeed)
        {
            walkSpeed = runSpeed = 0f;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            var controller = prefab != null ? prefab.GetComponent<SS3D.Systems.Entities.Humanoid.HumanoidLivingController>() : null;
            if (controller == null)
            {
                return false;
            }

            SerializedObject so = new(controller);
            float speed = so.FindProperty("_movementSpeed").floatValue;
            walkSpeed = speed * controller.WalkAnimatorValue;
            runSpeed = speed * controller.RunAnimatorValue * so.FindProperty("_peacefulRunSpeedFactor").floatValue;
            return true;
        }
    }
}
