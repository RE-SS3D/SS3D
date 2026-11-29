using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// What an open <see cref="SupplyCrate"/> shows inside it: scaled-down copies of up to <see cref="MaxItems"/>
    /// different items from its storage, lying on a bed of packing just under the rim. Visual only: the copies are
    /// bare meshes with no colliders or behaviours, and the real items stay hidden in the storage.
    /// </summary>
    public static class SupplyCrateContentsPreview
    {
        /// <summary>At most this many different items show.</summary>
        public const int MaxItems = 3;

        private static Mesh _cubeMesh;

        /// <summary>
        /// Builds the preview under <paramref name="crate"/> for a body whose mesh bounds are <paramref name="body"/>
        /// (crate space). Returns its root, whose first child is the packing and the rest are the items.
        /// </summary>
        public static Transform Build(Transform crate, Bounds body, AttachedContainer storage, Material packing)
        {
            List<Item> shown = new();
            HashSet<string> names = new();
            foreach (Item item in storage.Items)
            {
                if (item != null && names.Add(item.Name ?? item.name))
                {
                    shown.Add(item);
                    if (shown.Count == MaxItems)
                    {
                        break;
                    }
                }
            }

            Vector3 inner = new(Mathf.Max(0.1f, body.extents.x - 0.09f), 0f, Mathf.Max(0.1f, body.extents.z - 0.13f));
            float bedTop = body.max.y - 0.2f;
            float bedHeight = bedTop - body.min.y - 0.09f;

            Transform preview = new GameObject("ContentsPreview").transform;
            preview.gameObject.layer = crate.gameObject.layer;
            preview.SetParent(crate, false);
            Transform bed = AddPart(preview, "Packing", CubeMesh(), new[] { packing });
            bed.localPosition = new Vector3(body.center.x, bedTop - (bedHeight / 2f), body.center.z);
            bed.localScale = new Vector3(inner.x * 2f, bedHeight, inner.z * 2f);

            float cell = (inner.x * 2f) / Mathf.Max(1, shown.Count);
            float fit = Mathf.Min(cell * 0.85f, inner.z * 1.7f, 0.34f);
            for (int i = 0; i < shown.Count; i++)
            {
                Transform copy = CopyVisual(shown[i], preview);
                if (copy == null)
                {
                    continue;
                }

                // Lay it on its flattest side, turned a little, scaled to fit its share of the crate.
                Bounds bounds = LocalBounds(copy);
                Vector3 size = bounds.size;
                Quaternion flat = size.x < size.y && size.x <= size.z ? Quaternion.Euler(0f, 0f, 90f)
                    : size.z < size.y && size.z < size.x ? Quaternion.Euler(90f, 0f, 0f)
                    : Quaternion.identity;
                Quaternion turn = Quaternion.Euler(0f, (i * 47f) - 20f, 0f) * flat;
                float largest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                float scale = largest > 0.0001f ? Mathf.Min(1f, fit / largest) : 1f;

                copy.localRotation = turn;
                copy.localScale = Vector3.one * scale;
                Bounds placed = Transformed(bounds, Matrix4x4.TRS(Vector3.zero, turn, Vector3.one * scale));
                Vector3 slot = new(body.center.x - inner.x + (cell * (i + 0.5f)), bedTop, body.center.z + ((i % 2 == 0 ? 1f : -1f) * 0.04f));
                copy.localPosition = slot - new Vector3(placed.center.x, placed.min.y, placed.center.z);
            }

            return preview;
        }

        /// <summary>The number of items a preview built by <see cref="Build"/> shows.</summary>
        public static int ItemCount(Transform preview) => preview != null ? preview.childCount - 1 : 0;

        /// <summary>A copy of the item's meshes (static or skinned) under one transform, in the item's own space.</summary>
        private static Transform CopyVisual(Item item, Transform parent)
        {
            Transform copy = null;
            Matrix4x4 toItem = item.transform.worldToLocalMatrix;
            foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = renderer switch
                {
                    SkinnedMeshRenderer skinned => skinned.sharedMesh,
                    MeshRenderer when renderer.TryGetComponent(out MeshFilter filter) => filter.sharedMesh,
                    _ => null,
                };
                if (mesh == null)
                {
                    continue;
                }

                if (copy == null)
                {
                    copy = new GameObject(item.Name ?? item.name).transform;
                    copy.gameObject.layer = parent.gameObject.layer;
                    copy.SetParent(parent, false);
                }

                Matrix4x4 pose = toItem * renderer.transform.localToWorldMatrix;
                Transform part = AddPart(copy, renderer.name, mesh, renderer.sharedMaterials);
                part.localPosition = pose.GetPosition();
                part.localRotation = pose.rotation;
                part.localScale = pose.lossyScale;
            }

            return copy;
        }

        private static Transform AddPart(Transform parent, string name, Mesh mesh, Material[] materials)
        {
            GameObject part = new(name) { layer = parent.gameObject.layer };
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return part.transform;
        }

        /// <summary>The copy's bounds in its own space, from its parts' meshes.</summary>
        private static Bounds LocalBounds(Transform copy)
        {
            bool any = false;
            Bounds bounds = default;
            foreach (MeshFilter filter in copy.GetComponentsInChildren<MeshFilter>())
            {
                Transform part = filter.transform;
                Bounds placed = Transformed(filter.sharedMesh.bounds, Matrix4x4.TRS(part.localPosition, part.localRotation, part.localScale));
                if (!any)
                {
                    bounds = placed;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(placed);
                }
            }

            return bounds;
        }

        private static Bounds Transformed(Bounds bounds, Matrix4x4 matrix)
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

        private static Mesh CubeMesh()
        {
            if (_cubeMesh == null)
            {
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _cubeMesh = cube.GetComponent<MeshFilter>().sharedMesh;
                cube.Dispose(true);
            }

            return _cubeMesh;
        }
    }
}
