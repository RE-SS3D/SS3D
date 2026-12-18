using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// How big a parcel is drawn for what is in it (design disposal.md §4): its long side along the thing's long side, its
    /// flattest side up, so a rod makes a long thin parcel and a pill a small one.
    /// </summary>
    public static class ParcelShape
    {
        /// <summary>What the paper adds to each side, m.</summary>
        private const float Paper = 0.04f;

        /// <summary>No side is thinner than this, so a sheet of paper is still a parcel that can be clicked, m.</summary>
        private const float Thinnest = 0.14f;

        private const float Longest = 1.5f;

        /// <summary>A sheet of paper's long and short sides, m.</summary>
        private const float SheetLength = 0.323f;

        private const float SheetWidth = 0.246f;

        /// <summary>The most of a parcel's top its note covers, so there is still parcel to click.</summary>
        private const float NoteShare = 0.6f;

        /// <summary>How big the note on a parcel of this size is drawn: a whole sheet on a big one, less on a small one.</summary>
        public static float NoteScale(Vector3 parcel) =>
            Mathf.Min(1f, NoteShare * parcel.x / SheetLength, NoteShare * parcel.z / SheetWidth);

        /// <summary>A size's sides, longest first.</summary>
        public static Vector3 Sorted(Vector3 size)
        {
            float longest = Mathf.Max(size.x, size.y, size.z);
            float flattest = Mathf.Min(size.x, size.y, size.z);
            return new Vector3(longest, size.x + size.y + size.z - longest - flattest, flattest);
        }

        /// <summary>
        /// The scale that fits a parcel model of size <paramref name="parcel"/> (long side on x) round contents whose sides,
        /// longest first, are <paramref name="content"/>.
        /// </summary>
        public static Vector3 ScaleFor(Vector3 content, Vector3 parcel)
        {
            float Side(float length) => Mathf.Clamp(length + Paper, Thinnest, Longest);

            return new Vector3(Side(content.x) / parcel.x, Side(content.z) / parcel.y, Side(content.y) / parcel.z);
        }

        /// <summary>The size of what is drawn under <paramref name="root"/>, along its own axes; false when nothing is.</summary>
        public static bool TryMeasure(Transform root, out Vector3 size)
        {
            bool any = TryBounds(root, out Bounds bounds);
            size = Vector3.Scale(bounds.size, root.localScale);
            return any;
        }

        /// <summary>The box round what is drawn under <paramref name="root"/>, in its own space; false when nothing is.</summary>
        public static bool TryBounds(Transform root, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            Matrix4x4 toRoot = root.worldToLocalMatrix;
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = renderer is SkinnedMeshRenderer skinned
                    ? skinned.sharedMesh
                    : renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                // A look that is switched off (a bag's full shape) takes no room.
                if (mesh == null || !IsOn(renderer.transform, root))
                {
                    continue;
                }

                Matrix4x4 matrix = toRoot * renderer.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                    Vector3 point = matrix.MultiplyPoint3x4(mesh.bounds.center + Vector3.Scale(mesh.bounds.extents, sign));
                    if (any)
                    {
                        bounds.Encapsulate(point);
                    }
                    else
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                }
            }

            return any;
        }

        private static bool IsOn(Transform part, Transform root)
        {
            for (; part != null && part != root; part = part.parent)
            {
                if (!part.gameObject.activeSelf)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
