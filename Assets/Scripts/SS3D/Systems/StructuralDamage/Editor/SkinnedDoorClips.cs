#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// Builds a skinned door's Opening and Closing clips from its FBX's one action. Editor only, used by the firelock and
    /// external airlock recipes.
    /// </summary>
    public static class SkinnedDoorClips
    {
        // The FBX clip animates paths under the model root; the prefab's Animator sits one level up.
        // Closing plays the opening backwards. The exporter also bakes flat blend-shape curves; they're dropped, or the
        // animator would hold the hatch shape at 0 after the first open.
        public static AnimationClip WriteClip(AnimationClip source, string path, string modelChild, bool reverse, float speed = 1f)
        {
            AnimationClip clip = DB.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip();
                DB.CreateAsset(clip, path);
            }

            clip.ClearCurves();
            clip.frameRate = source.frameRate;
            float length = source.length;
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(source))
            {
                if (binding.type == typeof(SkinnedMeshRenderer))
                    continue;

                AnimationCurve curve = AnimationUtility.GetEditorCurve(source, binding);
                if (reverse)
                {
                    Keyframe[] keys = curve.keys.Select(key => new Keyframe(length - key.time, key.value, -key.outTangent, -key.inTangent))
                        .OrderBy(key => key.time).ToArray();
                    curve = new AnimationCurve(keys);
                }

                if (speed != 1f)
                {
                    curve = new AnimationCurve(curve.keys.Select(key =>
                        new Keyframe(key.time / speed, key.value, key.inTangent * speed, key.outTangent * speed)).ToArray());
                }

                EditorCurveBinding moved = binding;
                moved.path = string.IsNullOrEmpty(binding.path) ? modelChild : modelChild + "/" + binding.path;
                AnimationUtility.SetEditorCurve(clip, moved, curve);
            }

            clip.EnsureQuaternionContinuity();
            FlattenStillChannels(clip);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        /// <summary>
        /// Cuts every channel that never moves to two keys: a bone's position, rotation or scale, and only when all its
        /// components are flat, so the motion is unchanged. The FBX bakes every frame of every channel, and most of a door's
        /// bones stand still (four fifths of the keys). Also used on the secure airlocks' clips. Returns the keys removed.
        /// </summary>
        public static int FlattenStillChannels(AnimationClip clip)
        {
            List<EditorCurveBinding> bindings = new();
            List<AnimationCurve> curves = new();
            int removed = 0;
            foreach (IGrouping<(string, System.Type, string), EditorCurveBinding> channel in AnimationUtility.GetCurveBindings(clip)
                .GroupBy(binding => (binding.path, binding.type, ChannelOf(binding.propertyName))))
            {
                List<(EditorCurveBinding Binding, AnimationCurve Curve)> parts =
                    channel.Select(binding => (binding, AnimationUtility.GetEditorCurve(clip, binding))).ToList();
                if (!parts.All(part => IsStill(part.Curve)))
                    continue;

                foreach ((EditorCurveBinding binding, AnimationCurve curve) in parts.Where(part => part.Curve.length > 2))
                {
                    Keyframe first = curve.keys[0];
                    Keyframe last = curve.keys[curve.length - 1];
                    removed += curve.length - 2;
                    bindings.Add(binding);
                    curves.Add(new AnimationCurve(new Keyframe(first.time, first.value, 0f, 0f), new Keyframe(last.time, first.value, 0f, 0f)));
                }
            }

            if (bindings.Count > 0)
                AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());

            return removed;
        }

        private static string ChannelOf(string property)
        {
            int dot = property.LastIndexOf('.');
            return dot < 0 ? property : property.Substring(0, dot);
        }

        private static bool IsStill(AnimationCurve curve)
        {
            float value = curve.length > 0 ? curve.keys[0].value : 0f;
            return curve.keys.All(key => Mathf.Abs(key.value - value) <= 1e-5f);
        }
    }
}
#endif
