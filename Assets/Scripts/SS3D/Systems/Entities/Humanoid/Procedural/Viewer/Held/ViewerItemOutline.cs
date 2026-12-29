using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>A held item's box: its middle, its outline, and the line to a grip that a hand does not reach.</summary>
    internal static class ViewerItemOutline
    {
        private static readonly Color ReachColor = new(1f, 0.45f, 0.1f);

        /// <summary>An orange line when a hand does not reach its grip (more than a centimetre off).</summary>
        internal static void DrawReach(Vector3 hand, Vector3 grip)
        {
            if (Vector3.Distance(hand, grip) > 0.01f)
            {
                ProceduralDebugLines.Add(hand, grip, ReachColor);
            }
        }

        /// <summary>The item's renderers' bounds, as a box in the item's frame; false when it has no mesh.</summary>
        private static bool TryLocalBounds(Transform item, out Bounds local)
        {
            local = new Bounds();
            bool any = false;
            foreach (MeshFilter filter in item.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null)
                {
                    continue;
                }

                Bounds mesh = filter.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = mesh.center + Vector3.Scale(mesh.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    Vector3 point = item.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!any)
                    {
                        local = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        local.Encapsulate(point);
                    }
                }
            }

            return any;
        }

        /// <summary>The middle of the item's renderers' bounds, in the world (the item's own origin when it has no mesh): where a gizmo that moves the whole item sits.</summary>
        internal static Vector3 Centre(Transform item)
        {
            return TryLocalBounds(item, out Bounds local) ? item.TransformPoint(local.center) : item.position;
        }

        /// <summary>The item's renderers' bounds, as a box in the item's frame.</summary>
        internal static void Draw(Transform item, Color color)
        {
            if (!TryLocalBounds(item, out Bounds local))
            {
                return;
            }

            Vector3[] corners = new Vector3[8];
            for (int c = 0; c < 8; c++)
            {
                corners[c] = item.TransformPoint(local.center + Vector3.Scale(local.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)));
            }

            int[] edges = { 0, 1, 2, 3, 4, 5, 6, 7, 0, 2, 1, 3, 4, 6, 5, 7, 0, 4, 1, 5, 2, 6, 3, 7 };
            for (int e = 0; e < edges.Length; e += 2)
            {
                ProceduralDebugLines.Add(corners[edges[e]], corners[edges[e + 1]], color);
            }
        }
    }
}
