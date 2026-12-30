using SS3D.Rendering.URP;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// A bare copy of what an item looks like, to show where the item itself isn't: in an open supply crate, behind a vending
    /// machine's glass. It is only meshes that cast no shadow, with no colliders, behaviours or network object. A prefab will do
    /// for the item.
    /// </summary>
    public static class ItemMeshCopy
    {
        /// <summary>
        /// Copies the item's meshes (static or skinned) under one new child of <paramref name="parent"/>, each where it is in the
        /// item's own space. Null if there are none. Renderers that aren't part of its look, such as the hover outline's shells
        /// (<see cref="SelectionRenderingLayers.ExcludeFromSelectionPick"/>), are left out.
        /// </summary>
        /// <param name="shownOnly">Leaves out the parts that are switched off as well.</param>
        public static Transform Make(Item item, Transform parent, bool shownOnly = false)
        {
            Transform copy = null;
            Matrix4x4 toItem = item.transform.worldToLocalMatrix;
            foreach (Renderer source in item.GetComponentsInChildren<Renderer>(!shownOnly))
            {
                if ((shownOnly && !source.enabled)
                    || (source.renderingLayerMask & SelectionRenderingLayers.ExcludeFromSelectionPick) != 0)
                {
                    continue;
                }

                Mesh mesh = source switch
                {
                    SkinnedMeshRenderer skinned => skinned.sharedMesh,
                    MeshRenderer when source.TryGetComponent(out MeshFilter filter) => filter.sharedMesh,
                    _ => null,
                };
                if (mesh == null)
                {
                    continue;
                }

                if (copy == null)
                {
                    copy = Child(parent, item.Name ?? item.name);
                }

                Matrix4x4 pose = toItem * source.transform.localToWorldMatrix;
                Transform part = Child(copy, source.name);
                part.SetLocalPositionAndRotation(pose.GetPosition(), pose.rotation);
                part.localScale = pose.lossyScale;
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = part.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }

            return copy;
        }

        /// <summary>The bounds of a copy's meshes, from its own space through <paramref name="to"/>.</summary>
        public static Bounds BoundsOf(Transform copy, Matrix4x4 to)
        {
            bool any = false;
            Bounds bounds = default;
            foreach (MeshFilter filter in copy.GetComponentsInChildren<MeshFilter>())
            {
                Transform part = filter.transform;
                Bounds placed = Transformed(filter.sharedMesh.bounds, to * Matrix4x4.TRS(part.localPosition, part.localRotation, part.localScale));
                if (any)
                {
                    bounds.Encapsulate(placed);
                }
                else
                {
                    bounds = placed;
                    any = true;
                }
            }

            return bounds;
        }

        /// <summary>The bounds of a box's corners, each moved by <paramref name="matrix"/>.</summary>
        public static Bounds Transformed(Bounds bounds, Matrix4x4 matrix)
        {
            Bounds result = new(matrix.MultiplyPoint3x4(bounds.center), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                    (corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                result.Encapsulate(matrix.MultiplyPoint3x4(point));
            }

            return result;
        }

        private static Transform Child(Transform parent, string name)
        {
            GameObject child = new(name) { layer = parent.gameObject.layer };
            child.transform.SetParent(parent, false);
            return child.transform;
        }
    }
}
