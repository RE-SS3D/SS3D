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
        private static int LinesFrame = -1;
        private static Material LineMaterial;
        private static bool Hooked;

        public static void Add(Vector3 a, Vector3 b, Color color)
        {
            Hook();
            if (LinesFrame != Time.frameCount)
            {
                Lines.Clear();
                LinesFrame = Time.frameCount;
            }

            Lines.Add(new Line { A = a, B = b, Color = color });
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
            if (Lines.Count == 0 || LinesFrame != Time.frameCount)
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
            GL.PopMatrix();
        }
    }
}
