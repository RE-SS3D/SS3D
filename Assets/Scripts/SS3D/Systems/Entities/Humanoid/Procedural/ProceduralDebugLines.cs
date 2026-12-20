#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Per-frame debug lines drawn over every camera (Game and Scene view, through walls), so the gait can be read
    /// without the Gizmos toggle and in captured frames. Lines added in one frame are drawn that frame only.
    /// </summary>
    public static class ProceduralDebugLines
    {
        private struct Line
        {
            public Vector3 A;
            public Vector3 B;
            public Color Color;
        }

        private static readonly List<Line> Lines = new();
        private static readonly List<Vector3> TriangleVertices = new();
        private static readonly List<Color> TriangleColors = new();
        private static int LinesFrame = -1;
        private static Material LineMaterial;
        private static bool Hooked;

        public static void Add(Vector3 a, Vector3 b, Color color)
        {
            Begin();
            Lines.Add(new Line { A = a, B = b, Color = color });
        }

        /// <summary>A filled triangle, drawn this frame over every camera.</summary>
        public static void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            Begin();
            TriangleVertices.Add(a);
            TriangleVertices.Add(b);
            TriangleVertices.Add(c);
            TriangleColors.Add(color);
        }

        /// <summary>A flat quad from four corners in order, drawn this frame.</summary>
        public static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            Triangle(a, b, c, color);
            Triangle(a, c, d, color);
        }

        /// <summary>
        /// A line that is <paramref name="pixels"/> wide on <paramref name="camera"/>'s screen at any distance: a quad turned
        /// to the camera (the plain lines are one pixel). Built for that camera's view, so another camera shows it flat.
        /// </summary>
        public static void Thick(Camera camera, Vector3 a, Vector3 b, float pixels, Color color)
        {
            Vector3 side = Vector3.Cross(camera.transform.forward, b - a);
            if (side.sqrMagnitude < 1e-12f)
            {
                return;
            }

            side.Normalize();
            Vector3 fromA = side * (pixels * 0.5f * WorldPerPixel(camera, a));
            Vector3 fromB = side * (pixels * 0.5f * WorldPerPixel(camera, b));
            Quad(a + fromA, a - fromA, b - fromB, b + fromB, color);
        }

        /// <summary>How many metres one screen pixel spans at <paramref name="point"/>'s distance from <paramref name="camera"/>.</summary>
        public static float WorldPerPixel(Camera camera, Vector3 point)
        {
            float depth = Mathf.Max(0.05f, Vector3.Dot(point - camera.transform.position, camera.transform.forward));
            return 2f * depth * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, camera.pixelHeight);
        }

        private static void Begin()
        {
            Hook();
            if (LinesFrame != Time.frameCount)
            {
                Lines.Clear();
                TriangleVertices.Clear();
                TriangleColors.Clear();
                LinesFrame = Time.frameCount;
            }
        }

        public static void Circle(Vector3 centre, Vector3 normal, float radius, Color color, int segments = 16)
        {
            Vector3 tangent = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.forward).normalized;
            Vector3 bitangent = Vector3.Cross(normal, tangent);
            Vector3 previous = centre + (tangent * radius);
            for (int i = 1; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Vector3 point = centre + (((tangent * Mathf.Cos(angle)) + (bitangent * Mathf.Sin(angle))) * radius);
                Add(previous, point, color);
                previous = point;
            }
        }

        public static void Cross(Vector3 centre, float size, Color color)
        {
            Add(centre - (Vector3.right * size), centre + (Vector3.right * size), color);
            Add(centre - (Vector3.up * size), centre + (Vector3.up * size), color);
            Add(centre - (Vector3.forward * size), centre + (Vector3.forward * size), color);
        }

        private static void Hook()
        {
            if (Hooked)
            {
                return;
            }

            Hooked = true;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
        }

        private static void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if ((Lines.Count == 0 && TriangleColors.Count == 0) || LinesFrame != Time.frameCount)
            {
                return;
            }

            if (LineMaterial == null)
            {
                Shader shader = Shader.Find("Hidden/Internal-Colored");
                if (shader == null)
                {
                    return;
                }

                LineMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                LineMaterial.SetInt("_ZTest", (int)CompareFunction.Always);
                LineMaterial.SetInt("_ZWrite", 0);
                LineMaterial.SetInt("_Cull", (int)CullMode.Off);
                LineMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                LineMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            }

            GL.PushMatrix();
            GL.LoadProjectionMatrix(camera.projectionMatrix);
            GL.modelview = camera.worldToCameraMatrix;
            LineMaterial.SetPass(0);
            GL.Begin(GL.LINES);
            foreach (Line line in Lines)
            {
                GL.Color(line.Color);
                GL.Vertex(line.A);
                GL.Vertex(line.B);
            }

            GL.End();
            if (TriangleColors.Count > 0)
            {
                GL.Begin(GL.TRIANGLES);
                for (int i = 0; i < TriangleColors.Count; i++)
                {
                    GL.Color(TriangleColors[i]);
                    GL.Vertex(TriangleVertices[i * 3]);
                    GL.Vertex(TriangleVertices[(i * 3) + 1]);
                    GL.Vertex(TriangleVertices[(i * 3) + 2]);
                }

                GL.End();
            }

            GL.PopMatrix();
        }
    }
}
