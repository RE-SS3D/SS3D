using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Smoking
{
    /// <summary>The mesh a cloud of smoke is drawn with, filled anew every frame: a quad for each puff.</summary>
    internal sealed class SmokeMesh
    {
        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 1),
        };

        private const MeshUpdateFlags Quiet =
            MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        private readonly Vertex[] _vertices;
        private readonly ushort[] _indices;
        private int _vertexCount;
        private int _indexCount;

        public SmokeMesh(int puffs)
        {
            _vertices = new Vertex[puffs * 4];
            _indices = new ushort[puffs * 6];
            Mesh = new Mesh { name = "TobaccoSmoke", hideFlags = HideFlags.HideAndDontSave };
            Mesh.MarkDynamic();
            Mesh.SetVertexBufferParams(_vertices.Length, Layout);
            Mesh.SetIndexBufferParams(_indices.Length, IndexFormat.UInt16);
        }

        public Mesh Mesh { get; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            public Vector3 Position;
            public Vector4 Shape;
            public float Alpha;
        }

        public void Begin()
        {
            _vertexCount = 0;
            _indexCount = 0;
        }

        /// <param name="age">0 fresh to just under 1: how far it has broken up.</param>
        public void AddPuff(Vector3 at, float radius, float alpha, float seed, float age)
        {
            int first = _vertexCount;
            for (int corner = 0; corner < 4; corner++)
            {
                _vertices[_vertexCount++] = new Vertex
                {
                    Position = at,
                    Shape = new Vector4(corner is 1 or 2 ? 1f : -1f, corner >= 2 ? 1f : -1f, radius, SeedAndAge(seed, age)),
                    Alpha = alpha,
                };
            }

            AddQuad(first, first + 1, first + 2, first + 3);
        }

        public void End(Bounds bounds)
        {
            Mesh.SetVertexBufferData(_vertices, 0, 0, _vertexCount, 0, Quiet);
            Mesh.SetIndexBufferData(_indices, 0, 0, _indexCount, Quiet);
            Mesh.subMeshCount = 1;
            Mesh.SetSubMesh(0, new SubMeshDescriptor(0, _indexCount) { bounds = bounds, vertexCount = _vertexCount }, Quiet);
            Mesh.bounds = bounds;
        }

        // The shader takes them apart: the seed whole, the age as the fraction.
        private static float SeedAndAge(float seed, float age) => Mathf.Floor(seed * 200f) + Mathf.Clamp(age, 0f, 0.99f);

        private void AddQuad(int a, int b, int c, int d)
        {
            _indices[_indexCount++] = (ushort)a;
            _indices[_indexCount++] = (ushort)b;
            _indices[_indexCount++] = (ushort)c;
            _indices[_indexCount++] = (ushort)a;
            _indices[_indexCount++] = (ushort)c;
            _indices[_indexCount++] = (ushort)d;
        }
    }
}
