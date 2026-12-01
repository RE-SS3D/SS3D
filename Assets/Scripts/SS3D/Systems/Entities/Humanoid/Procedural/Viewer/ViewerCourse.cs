using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Builds the viewer's test floor at runtime: a checkered ground (0.5 m squares, so sliding feet show) and one
    /// identical obstacle lane per body along +Z: flat start, ramp up, landing, deep stairs down, flat, steep stairs
    /// up, landing, ramp down.
    /// </summary>
    public static class ViewerCourse
    {
        public const float RampHeight = 0.6f;

        private static readonly Color GroundA = new(0.55f, 0.57f, 0.6f);
        private static readonly Color GroundB = new(0.42f, 0.44f, 0.47f);
        private static readonly Color RampColor = new(0.55f, 0.62f, 0.72f);
        private static readonly Color StairColor = new(0.72f, 0.64f, 0.52f);

        public static GameObject Build(Transform parent, float[] laneCentres)
        {
            GameObject root = new("Course");
            root.transform.SetParent(parent, false);
            Texture2D checker = CreateChecker();

            CreateBox(root.transform, "Ground", new Vector3(0f, -0.25f, 15f), new Vector3(40f, 0.5f, 60f), Quaternion.identity, checker, GroundA);
            foreach (float x in laneCentres)
            {
                BuildLane(root.transform, x, checker);
            }

            return root;
        }

        private static void BuildLane(Transform parent, float x, Texture2D checker)
        {
            const float width = 2.4f;
            Transform lane = new GameObject($"Lane {x:0.0}").transform;
            lane.SetParent(parent, false);

            // Ramp up, z 8 → 12.
            CreateRamp(lane, x, 8f, 12f, 0f, RampHeight, width, checker);
            // Landing, z 12 → 15.
            CreateBlock(lane, "Landing", x, 12f, 15f, RampHeight, width, checker, RampColor);
            // Deep stairs down (0.15 m rise, 0.75 m run), z 15 → 17.25.
            for (int i = 0; i < 3; i++)
            {
                float top = RampHeight - (0.15f * (i + 1));
                CreateBlock(lane, $"Stair Down {i}", x, 15f + (0.75f * i), 15f + (0.75f * (i + 1)), top, width, checker, StairColor);
            }

            // Steep stairs up (0.15 m rise, 0.35 m run), z 21 → 22.4.
            for (int i = 0; i < 4; i++)
            {
                float top = 0.15f * (i + 1);
                float end = i == 3 ? 25f : 21f + (0.35f * (i + 1));
                CreateBlock(lane, $"Stair Up {i}", x, 21f + (0.35f * i), end, top, width, checker, StairColor);
            }

            // Ramp down, z 25 → 29.
            CreateRamp(lane, x, 25f, 29f, RampHeight, 0f, width, checker);
        }

        private static void CreateBlock(Transform parent, string name, float x, float zStart, float zEnd, float top, float width, Texture2D checker, Color color)
        {
            const float depth = 0.5f;
            Vector3 size = new(width, top + depth, zEnd - zStart);
            Vector3 centre = new(x, (top - depth) * 0.5f, (zStart + zEnd) * 0.5f);
            CreateBox(parent, name, centre, size, Quaternion.identity, checker, color);
        }

        private static void CreateRamp(Transform parent, float x, float zStart, float zEnd, float yStart, float yEnd, float width, Texture2D checker)
        {
            const float thickness = 0.4f;
            Vector3 start = new(x, yStart, zStart);
            Vector3 end = new(x, yEnd, zEnd);
            Vector3 along = end - start;
            Quaternion rotation = Quaternion.LookRotation(along.normalized, Vector3.up);
            Vector3 normal = rotation * Vector3.up;
            Vector3 centre = ((start + end) * 0.5f) - (normal * (thickness * 0.5f));
            CreateBox(parent, "Ramp", centre, new Vector3(width, thickness, along.magnitude), rotation, checker, RampColor);
        }

        private static void CreateBox(Transform parent, string name, Vector3 centre, Vector3 size, Quaternion rotation, Texture2D checker, Color tint)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.SetPositionAndRotation(centre, rotation);
            box.transform.localScale = size;

            Renderer renderer = box.GetComponent<Renderer>();
            Material material = CreateMaterial(checker, tint);
            // Tile the checker so a square is 1 m on the top face.
            material.mainTextureScale = new Vector2(size.x, size.z);
            renderer.sharedMaterial = material;
        }

        private static Material CreateMaterial(Texture2D checker, Color tint)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            Material material = new(shader) { name = "Viewer Course" };
            material.mainTexture = checker;
            material.color = tint;
            if (material.HasProperty("_Smoothness"))
            {
                material.SetFloat("_Smoothness", 0.1f);
            }

            return material;
        }

        private static Texture2D CreateChecker()
        {
            const int size = 64;
            Texture2D texture = new(size, size, TextureFormat.RGBA32, true)
            {
                name = "Viewer Checker",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat,
                anisoLevel = 4,
            };
            Color light = Color.white;
            Color dark = new(GroundB.r / GroundA.r, GroundB.g / GroundA.g, GroundB.b / GroundA.b);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool odd = ((x / (size / 2)) + (y / (size / 2))) % 2 == 1;
                    bool line = x % (size / 2) == 0 || y % (size / 2) == 0;
                    texture.SetPixel(x, y, line ? dark * 0.85f : odd ? dark : light);
                }
            }

            texture.Apply();
            return texture;
        }
    }
}
