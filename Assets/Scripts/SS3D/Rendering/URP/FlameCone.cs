using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// The additive flame a jetpack thruster and a lit welder burn with: one cone mesh and one material for every flame,
    /// made on first use (an asset cache, not session state). The cone runs from the mouth to its tip along +z with a
    /// radius of 1 at the mouth and a length of 1, so its transform's scale is its size.
    /// </summary>
    public static class FlameCone
    {
        /// <summary>Points around the cone, and rings along it.</summary>
        private const int Sides = 14;
        private const int Rings = 10;

        private static readonly SharedAssets Shared = new();
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int CoreId = Shader.PropertyToID("_Core");

        /// <summary>A flame under <paramref name="parent"/>, to be posed, scaled and <see cref="Feed"/>.</summary>
        public static MeshRenderer Create(Transform parent, string name)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Mesh();
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (Shared.Material == null)
            {
                Shader shader = Resources.Load<Shader>("Jetpack/JetpackFlame");
                if (shader != null)
                {
                    Shared.Material = new Material(shader) { name = "FlameCone" };
                }
            }

            renderer.sharedMaterial = Shared.Material;
            return renderer;
        }

        /// <summary>
        /// Sets how bright a flame burns this frame; <paramref name="core"/> 1 burns white at the heart, 0 is a haze.
        /// <paramref name="block"/> is the caller's, reused.
        /// </summary>
        public static void Feed(Renderer flame, MaterialPropertyBlock block, float intensity, float core)
        {
            block.SetFloat(IntensityId, intensity);
            block.SetFloat(CoreId, core);
            flame.SetPropertyBlock(block);
        }

        /// <summary>
        /// Radius 1 at the mouth, swelling a little, then drawn out to a point at z = 1 (a teardrop of thrust). uv.x runs
        /// around it, uv.y from mouth to tip; normals point out, for the shader's glow.
        /// </summary>
        private static Mesh Mesh()
        {
            if (Shared.Mesh != null)
            {
                return Shared.Mesh;
            }

            int ring = Sides + 1;
            Vector3[] vertices = new Vector3[ring * (Rings + 1)];
            Vector3[] normals = new Vector3[vertices.Length];
            Vector2[] uv = new Vector2[vertices.Length];
            for (int r = 0; r <= Rings; r++)
            {
                float along = r / (float)Rings;
                float swell = 1f + (0.45f * Mathf.Sin(Mathf.Clamp01(along / 0.25f) * Mathf.PI * 0.5f));
                float radius = swell * Mathf.Pow(1f - along, 1.15f);
                for (int s = 0; s <= Sides; s++)
                {
                    float angle = s / (float)Sides * Mathf.PI * 2f;
                    Vector3 round = new(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                    int i = (r * ring) + s;
                    vertices[i] = (round * radius) + new Vector3(0f, 0f, along);
                    normals[i] = round;
                    uv[i] = new Vector2(s / (float)Sides, along);
                }
            }

            int[] triangles = new int[Rings * Sides * 6];
            int t = 0;
            for (int r = 0; r < Rings; r++)
            {
                for (int s = 0; s < Sides; s++)
                {
                    int a = (r * ring) + s;
                    int b = a + ring;
                    triangles[t++] = a;
                    triangles[t++] = b;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + 1;
                    triangles[t++] = b;
                    triangles[t++] = b + 1;
                }
            }

            Shared.Mesh = new Mesh { name = "FlameCone", vertices = vertices, normals = normals, uv = uv, triangles = triangles };
            Shared.Mesh.bounds = new Bounds(new Vector3(0f, 0f, 0.5f), new Vector3(3f, 3f, 1.2f));
            return Shared.Mesh;
        }

        private sealed class SharedAssets
        {
            public Material Material;
            public Mesh Mesh;
        }
    }
}
