using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Which bones a <see cref="RagdollPoseSnapshot"/> carries, in which order: every ragdoll part and every bone between
    /// a part and the hips (a Human's <c>chest</c> and <c>neck</c>, which no rigidbody moves but whose turn places the
    /// shoulders and the head), parents before children, the hips first. Every peer builds it from the same prefab, so the
    /// order agrees without being sent.
    /// </summary>
    public static class RagdollPoseRig
    {
        public static Transform[] Bones(Transform hips, IEnumerable<Transform> parts)
        {
            HashSet<Transform> wanted = new() { hips };
            foreach (Transform part in parts)
            {
                for (Transform bone = part; bone != null && bone != hips && bone.IsChildOf(hips); bone = bone.parent)
                {
                    wanted.Add(bone);
                }
            }

            List<Transform> ordered = new(wanted.Count);
            Collect(hips, wanted, ordered);
            return ordered.ToArray();
        }

        private static void Collect(Transform bone, HashSet<Transform> wanted, List<Transform> ordered)
        {
            if (!wanted.Contains(bone))
            {
                return;
            }

            ordered.Add(bone);
            for (int i = 0; i < bone.childCount; i++)
            {
                Collect(bone.GetChild(i), wanted, ordered);
            }
        }
    }
}
