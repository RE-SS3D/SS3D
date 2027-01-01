using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// A copy of what something looks like that keeps its hierarchy: its transforms with their meshes and materials, the skins bound to
    /// the copied bones, and no other component. Unlike <see cref="SS3D.Systems.Inventory.Items.ItemMeshCopy"/> (flat, for display in the
    /// game), its parts can be found by name and its bones posed.
    /// </summary>
    internal static class ViewerVisualCopy
    {
        /// <summary>Copies <paramref name="source"/> under <paramref name="parent"/>; <paramref name="copies"/> is filled with each transform's copy.</summary>
        /// <param name="source">What to copy, with everything under it.</param>
        /// <param name="parent">What the copy goes under.</param>
        /// <param name="copies">From each transform copied to its copy.</param>
        /// <param name="forPosing">
        /// For a body about to be posed: only what is drawn, with skins that keep their bounds up to date as the bones move. Otherwise
        /// every renderer is copied, and the switched-off ones are the caller's to switch off.
        /// </param>
        internal static Transform Make(Transform source, Transform parent, Dictionary<Transform, Transform> copies, bool forPosing)
        {
            Transform copy = CopyTree(source, parent, copies);
            foreach (SkinnedMeshRenderer skin in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!forPosing || skin.enabled)
                {
                    CopySkin(skin, copies, forPosing);
                }
            }

            foreach (MeshRenderer renderer in source.GetComponentsInChildren<MeshRenderer>(true))
            {
                if ((!forPosing || renderer.enabled) && renderer.TryGetComponent(out MeshFilter filter))
                {
                    GameObject at = copies[renderer.transform].gameObject;
                    at.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    at.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
                }
            }

            return copy;
        }

        private static Transform CopyTree(Transform source, Transform parent, Dictionary<Transform, Transform> copies)
        {
            GameObject copy = new(source.name);
            copy.SetActive(source.gameObject.activeSelf);
            Transform copyTransform = copy.transform;
            copyTransform.SetParent(parent, false);
            copyTransform.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
            copyTransform.localScale = source.localScale;
            copies[source] = copyTransform;
            for (int i = 0; i < source.childCount; i++)
            {
                CopyTree(source.GetChild(i), copyTransform, copies);
            }

            return copyTransform;
        }

        // A bone outside what was copied is left out.
        private static void CopySkin(SkinnedMeshRenderer source, Dictionary<Transform, Transform> copies, bool forPosing)
        {
            Transform[] bones = source.bones;
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i] = CopyOf(bones[i], copies);
            }

            SkinnedMeshRenderer copy = copies[source.transform].gameObject.AddComponent<SkinnedMeshRenderer>();
            copy.sharedMesh = source.sharedMesh;
            copy.sharedMaterials = source.sharedMaterials;
            copy.bones = bones;
            copy.rootBone = CopyOf(source.rootBone, copies);
            copy.localBounds = source.localBounds;
            copy.updateWhenOffscreen = forPosing || source.updateWhenOffscreen;
            for (int i = 0; source.sharedMesh != null && i < source.sharedMesh.blendShapeCount; i++)
            {
                copy.SetBlendShapeWeight(i, source.GetBlendShapeWeight(i));
            }
        }

        private static Transform CopyOf(Transform source, Dictionary<Transform, Transform> copies) =>
            source != null && copies.TryGetValue(source, out Transform copy) ? copy : null;
    }
}
