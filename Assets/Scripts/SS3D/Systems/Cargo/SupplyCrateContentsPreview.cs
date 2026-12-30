using System.Collections.Generic;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// What an open <see cref="SupplyCrate"/> shows inside it: scaled-down copies of up to <see cref="MaxItems"/>
    /// different items from its storage, lying side by side in its packing chips. Visual only: the copies are bare
    /// meshes with no colliders or behaviours, and the real items stay hidden in the storage.
    /// </summary>
    public static class SupplyCrateContentsPreview
    {
        /// <summary>At most this many different items show.</summary>
        public const int MaxItems = 3;

        /// <summary>The ordered goods in <paramref name=storage/>: everything but paperwork (the packing slip).</summary>
        public static int GoodsCount(AttachedContainer storage)
        {
            int count = 0;
            foreach (Item item in storage.Items)
            {
                count += item != null && !item.TryGetComponent(out SS3D.Systems.Paper.Paper _) ? 1 : 0;
            }

            return count;
        }

        /// <summary>
        /// Builds the preview under <paramref name="crate"/> for a body whose mesh bounds are <paramref name="body"/>
        /// (in <paramref name="crate"/>'s space), with the items' undersides at height <paramref name="floor"/>.
        /// Returns its root, one child per item.
        /// </summary>
        public static Transform Build(Transform crate, Bounds body, float floor, AttachedContainer storage)
        {
            List<Item> shown = new();
            HashSet<string> names = new();
            foreach (Item item in storage.Items)
            {
                // The packing slip is paperwork, not part of the order: the preview keeps its places for the goods.
                if (item != null && !item.TryGetComponent(out SS3D.Systems.Paper.Paper _) && names.Add(item.Name ?? item.name))
                {
                    shown.Add(item);
                    if (shown.Count == MaxItems)
                    {
                        break;
                    }
                }
            }

            // Eiko's crates have walls about 9 cm thick (13 cm front and back with the trim).
            Vector3 inner = new(Mathf.Max(0.1f, body.extents.x - 0.09f), 0f, Mathf.Max(0.1f, body.extents.z - 0.13f));

            Transform preview = new GameObject("ContentsPreview").transform;
            preview.gameObject.layer = crate.gameObject.layer;
            preview.SetParent(crate, false);

            float cell = (inner.x * 2f) / Mathf.Max(1, shown.Count);
            float fit = Mathf.Min(cell * 0.9f, inner.z * 1.8f, 0.3f);
            for (int i = 0; i < shown.Count; i++)
            {
                Transform copy = Copy(shown[i], preview);
                if (copy == null)
                {
                    continue;
                }

                // Lay it on its flattest side, turned a little, scaled to fit its share of the crate.
                Bounds bounds = ItemMeshCopy.BoundsOf(copy, Matrix4x4.identity);
                Vector3 size = bounds.size;
                Quaternion flat = size.x < size.y && size.x <= size.z ? Quaternion.Euler(0f, 0f, 90f)
                    : size.z < size.y && size.z < size.x ? Quaternion.Euler(90f, 0f, 0f)
                    : Quaternion.identity;
                Quaternion turn = Quaternion.Euler(0f, (i * 47f) - 20f, 0f) * flat;
                float largest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                float scale = largest > 0.0001f ? Mathf.Min(1f, fit / largest) : 1f;

                copy.localRotation = turn;
                copy.localScale = Vector3.one * scale;
                Bounds placed = ItemMeshCopy.Transformed(bounds, Matrix4x4.TRS(Vector3.zero, turn, Vector3.one * scale));
                Vector3 slot = new(body.center.x - inner.x + (cell * (i + 0.5f)), floor, body.center.z + ((i % 2 == 0 ? 1f : -1f) * 0.04f));
                copy.localPosition = slot - new Vector3(placed.center.x, placed.min.y, placed.center.z);
            }

            return preview;
        }

        /// <summary>The number of items a preview built by <see cref="Build"/> shows.</summary>
        public static int ItemCount(Transform preview) => preview != null ? preview.childCount : 0;

        /// <summary>A copy of the item's look, lit by the crate it lies in and not by probes. Null if it has no meshes.</summary>
        private static Transform Copy(Item item, Transform parent)
        {
            Transform copy = ItemMeshCopy.Make(item, parent);
            if (copy == null)
            {
                return null;
            }

            foreach (MeshRenderer renderer in copy.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            return copy;
        }
    }
}
