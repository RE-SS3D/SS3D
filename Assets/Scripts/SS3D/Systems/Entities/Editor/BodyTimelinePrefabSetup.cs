#if UNITY_EDITOR
using FishNet.Component.Animating;
using FishNet.Component.Transforming;
using FishNet.Object;
using SS3D.Systems.Entities.Humanoid;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): the body's state goes on its one timeline
    /// (Documents/architecture/2026-12_body-network-state.md): the ragdoll pose as one snapshot a tick (Phase 1), the root in
    /// the motion stream (Phase 2, S4), every Animator parameter written on each peer from the timeline (S5). Removes every
    /// <see cref="NetworkTransform"/> from <c>Human.prefab</c>, the root's and each <see cref="RagdollPart"/> bone's, and its
    /// <see cref="NetworkAnimator"/>, puts <see cref="BodyTimeline"/> on the root, and rebuilds the root NetworkObject's
    /// behaviour list. Idempotent: a second run changes nothing.
    /// </summary>
    public static class BodyTimelinePrefabSetup
    {
        /// <summary>How many NetworkTransforms and NetworkAnimators it removed, and whether it added the component.</summary>
        public static (int removed, bool added) Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(BodyDraggablePrefabSetup.HumanPrefabPath);
            try
            {
                NetworkTransform[] transforms = root.GetComponentsInChildren<NetworkTransform>(true);
                foreach (NetworkTransform networkTransform in transforms)
                {
                    Object.DestroyImmediate(networkTransform, true);
                }

                NetworkAnimator[] animators = root.GetComponentsInChildren<NetworkAnimator>(true);
                foreach (NetworkAnimator networkAnimator in animators)
                {
                    Object.DestroyImmediate(networkAnimator, true);
                }

                int removed = transforms.Length + animators.Length;

                bool added = root.GetComponent<BodyTimeline>() == null;
                if (added)
                {
                    root.AddComponent<BodyTimeline>();
                }

                if (removed > 0 || added)
                {
                    HumanPrefabHygiene.RebuildNetworkBehaviours(root.GetComponent<NetworkObject>());
                    PrefabUtility.SaveAsPrefabAsset(root, BodyDraggablePrefabSetup.HumanPrefabPath);
                    UnityEngine.Debug.Log($"[BodyTimelinePrefabSetup] Removed {transforms.Length} NetworkTransform(s), {animators.Length} NetworkAnimator(s); "
                        + $"BodyTimeline {(added ? "added" : "already present")}");
                }

                return (removed, added);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
