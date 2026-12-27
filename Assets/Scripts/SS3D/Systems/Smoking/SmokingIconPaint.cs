using System.Collections.Generic;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// What burns in the inventory icon of a lit lighter or smoke. The icon swaps every material for a flat one
    /// (<see cref="IconPreviewGenerator"/>), which the flames and embers of the world don't survive, so these are plain colours.
    /// </summary>
    internal static class SmokingIconPaint
    {
        private const int Sides = 14;
        private const int Rings = 12;

        private static readonly Color FlameCore = new(1f, 0.93f, 0.55f);
        private static readonly Color FlameEdge = new(1f, 0.5f, 0.1f);
        private static readonly Color EmberGlow = new(1f, 0.42f, 0.08f);
        private static readonly Color AshGrey = new(0.27f, 0.26f, 0.26f);
        private static readonly SharedAssets Shared = new();

        /// <summary>The end of a lit smoke.</summary>
        public static Material Ember => Paint(ref Shared.Ember, EmberGlow);

        /// <summary>The end of one that is out.</summary>
        public static Material Ash => Paint(ref Shared.Ash, AshGrey);

        /// <summary>Stands a flame on <paramref name="wick"/> along its up, <paramref name="length"/> and <paramref name="radius"/> in metres.</summary>
        public static void AddFlame(Transform wick, float length, float radius)
        {
            var flame = new GameObject("IconFlame");
            flame.transform.SetParent(wick, false);
            Vector3 scale = wick.lossyScale;
            flame.transform.localScale = new Vector3(radius / scale.x, length / scale.y, radius / scale.z);
            flame.AddComponent<MeshFilter>().sharedMesh = FlameMesh();
            flame.AddComponent<MeshRenderer>().sharedMaterials = new[] { Paint(ref Shared.Core, FlameCore), Paint(ref Shared.Edge, FlameEdge) };
        }

        // A flat colour, unshaded, that comes out of the swap as it is.
        private static Material Paint(ref Material paint, Color color)
        {
            if (paint == null)
            {
                paint = new Material(Shader.Find(IconPreviewGenerator.ObjectIconShaderName)) { name = "SmokingIconPaint", hideFlags = HideFlags.HideAndDontSave };
                paint.SetColor("_Color", Color.black);
                paint.SetTexture("_EmissionMap", Texture2D.whiteTexture);
                paint.SetColor("_EmissionColor", color.linear);
            }

            return paint;
        }

        // A drop a unit high and wide: a pale core, inside a hull whose near side is left out so that the core shows.
        private static Mesh FlameMesh()
        {
            if (Shared.Flame != null)
            {
                return Shared.Flame;
            }

            var vertices = new List<Vector3>();
            var core = new List<int>();
            var hull = new List<int>();
            AddDrop(vertices, core, 0.04f, 0.6f, 0.58f, isInsideOut: false);
            AddDrop(vertices, hull, 0f, 1f, 1f, isInsideOut: true);
            Shared.Flame = new Mesh { name = "SmokingIconFlame", hideFlags = HideFlags.HideAndDontSave, subMeshCount = 2 };
            Shared.Flame.SetVertices(vertices);
            Shared.Flame.SetTriangles(core, 0);
            Shared.Flame.SetTriangles(hull, 1);
            Shared.Flame.RecalculateNormals();
            Shared.Flame.RecalculateBounds();
            return Shared.Flame;
        }

        private static void AddDrop(List<Vector3> vertices, List<int> triangles, float bottom, float height, float radius, bool isInsideOut)
        {
            int first = vertices.Count;
            for (int ring = 0; ring <= Rings; ring++)
            {
                // Round below, drawn out to a point above.
                float t = ring / (float)Rings;
                float wide = radius * Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.6f)) * Mathf.Lerp(1f, 0.75f, t);
                for (int side = 0; side < Sides; side++)
                {
                    float angle = side * 2f * Mathf.PI / Sides;
                    vertices.Add(new Vector3(Mathf.Cos(angle) * wide, bottom + (height * t), Mathf.Sin(angle) * wide));
                }
            }

            for (int ring = 0; ring < Rings; ring++)
            {
                for (int side = 0; side < Sides; side++)
                {
                    int a = first + (ring * Sides) + side;
                    int b = first + (ring * Sides) + ((side + 1) % Sides);
                    triangles.AddRange(isInsideOut
                        ? new[] { a, b, a + Sides, b, b + Sides, a + Sides }
                        : new[] { a, a + Sides, b, b, a + Sides, b + Sides });
                }
            }
        }

        private sealed class SharedAssets
        {
            public Material Core;
            public Material Edge;
            public Material Ember;
            public Material Ash;
            public Mesh Flame;
        }
    }
}
