#if UNITY_EDITOR
using System.Collections.Generic;
using FishNet.Component.Transforming;
using FishNet.Object;
using SS3D.Systems.Entities.Humanoid;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): the ragdoll pose goes as one snapshot a tick
    /// (Documents/architecture/2026-12_body-network-state.md Phase 1). Removes the <see cref="NetworkTransform"/> from every
    /// <see cref="RagdollPart"/> bone of <c>Human.prefab</c>, keeps the root's, puts <see cref="RagdollPoseSync"/> on the root,
    /// and rebuilds the root NetworkObject's behaviour list. Idempotent: a second run changes nothing.
    /// </summary>
    public static class RagdollPoseSyncPrefabSetup
    {
        /// <summary>How many bone NetworkTransforms it removed, and whether it added the component.</summary>
        public static (int removed, bool added) Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(BodyDraggablePrefabSetup.HumanPrefabPath);
            try
            {
                List<NetworkTransform> boneTransforms = new();
                foreach (RagdollPart part in root.GetComponentsInChildren<RagdollPart>(true))
                {
                    if (part.gameObject != root && part.TryGetComponent(out NetworkTransform networkTransform))
                    {
                        boneTransforms.Add(networkTransform);
                    }
                }

                foreach (NetworkTransform networkTransform in boneTransforms)
                {
                    Object.DestroyImmediate(networkTransform, true);
                }

                bool added = root.GetComponent<RagdollPoseSync>() == null;
                if (added)
                {
                    root.AddComponent<RagdollPoseSync>();
                }

                if (boneTransforms.Count > 0 || added)
                {
                    HumanPrefabHygiene.RebuildNetworkBehaviours(root.GetComponent<NetworkObject>());
                    PrefabUtility.SaveAsPrefabAsset(root, BodyDraggablePrefabSetup.HumanPrefabPath);
                    UnityEngine.Debug.Log($"[RagdollPoseSyncPrefabSetup] Removed {boneTransforms.Count} bone NetworkTransform(s); "
                        + $"RagdollPoseSync {(added ? "added" : "already present")}");
                }

                return (boneTransforms.Count, added);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
