using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Health.Editor
{
    /// <summary>Finds where a body piece was cut off its neighbours, for <see cref="BodyPartBakeRecipe"/>.</summary>
    internal static class BodyPartCuts
    {
        // The material of the caps closing a body piece where it was cut off its neighbours.
        private const string CutMaterial = "HumanCut";

        // Metres apart two caps are at most to face each other inside a joined part.
        private const float CapTwinDistance = 0.015f;

        // Where a body piece was cut off its neighbours: the middle of each of its cut caps (its HumanCut faces), biggest
        // first. Two caps in one place face each other inside a joined part (an arm's wrist on its hand's), not a cut.
        // `sourceOf` gives the mesh each vertex came from (null: all one).
        public static Vector3[] Caps(IReadOnlyList<Vector3> vertices, IReadOnlyList<int> capTriangles, int[] sourceOf = null)
        {
            // Welded by place first, so a cap split along a UV seam is still one cap; never across two source meshes,
            // so the two caps of a joined wrist stay two.
            Dictionary<(int, Vector3Int), int> welds = new();
            int[] weld = new int[vertices.Count];
            List<Vector3> places = new();
            for (int v = 0; v < vertices.Count; v++)
            {
                (int, Vector3Int) key = (sourceOf != null ? sourceOf[v] : 0, Vector3Int.RoundToInt(vertices[v] * 10000f));
                if (!welds.TryGetValue(key, out int welded))
                {
                    welded = places.Count;
                    welds.Add(key, welded);
                    places.Add(vertices[v]);
                }

                weld[v] = welded;
            }

            int[] capOf = Enumerable.Range(0, places.Count).ToArray();
            int Find(int i)
            {
                while (capOf[i] != i)
                {
                    capOf[i] = capOf[capOf[i]];
                    i = capOf[i];
                }

                return i;
            }

            HashSet<int> onCap = new();
            for (int t = 0; t < capTriangles.Count; t += 3)
            {
                int a = weld[capTriangles[t]];
                onCap.Add(a);
                for (int e = 1; e < 3; e++)
                {
                    int b = weld[capTriangles[t + e]];
                    onCap.Add(b);
                    capOf[Find(b)] = Find(a);
                }
            }

            List<(Vector3 Middle, int Size)> caps = onCap.GroupBy(Find)
                .Select(cap => (cap.Aggregate(Vector3.zero, (sum, v) => sum + places[v]) / cap.Count(), cap.Count()))
                .ToList();
            return caps
                .Where((cap, i) => !caps.Where((_, j) => j != i)
                    .Any(other => Vector3.Distance(other.Middle, cap.Middle) < CapTwinDistance))
                .OrderByDescending(cap => cap.Size)
                .Take(6)
                .Select(cap => cap.Middle)
                .ToArray();
        }

        public static int[] Triangles(IReadOnlyList<Material> materials, Func<int, IEnumerable<int>> triangles)
        {
            return Enumerable.Range(0, materials.Count)
                .Where(group => materials[group] != null && materials[group].name == CutMaterial)
                .SelectMany(triangles)
                .ToArray();
        }
    }
}
