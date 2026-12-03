#if UNITY_EDITOR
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
    /// the motion stream (Phase 2, S4). Removes every <see cref="NetworkTransform"/> from <c>Human.prefab</c>, the root's and
    /// each <see cref="RagdollPart"/> bone's, puts <see cref="BodyTimeline"/> on the root, and rebuilds the root
    /// NetworkObject's behaviour list. Idempotent: a second run changes nothing.
    /// </summary>
    public static class BodyTimelinePrefabSetup
    {
        /// <summary>How many NetworkTransforms it removed, and whether it added the component.</summary>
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

                bool added = root.GetComponent<BodyTimeline>() == null;
                if (added)
                {
                    root.AddComponent<BodyTimeline>();
                }

                if (transforms.Length > 0 || added)
                {
                    HumanPrefabHygiene.RebuildNetworkBehaviours(root.GetComponent<NetworkObject>());
                    PrefabUtility.SaveAsPrefabAsset(root, BodyDraggablePrefabSetup.HumanPrefabPath);
                    UnityEngine.Debug.Log($"[BodyTimelinePrefabSetup] Removed {transforms.Length} NetworkTransform(s); "
                        + $"BodyTimeline {(added ? "added" : "already present")}");
                }

                return (transforms.Length, added);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
