using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// The flakes a dusted person comes off in (<see cref="DustAway"/>): one mesh of loose squares lying all over them, as
    /// thick everywhere, each with the colour of what it lies on. The shader turns them to the camera and carries them off.
    /// </summary>
    internal static class DustFlakes
    {
        /// <summary>
        /// Flakes over <paramref name="parts"/>, a submesh for each, where they stand in the world.
        /// <paramref name="places"/> is where each lies. A mesh kept on the graphics card alone gets none.
        /// </summary>
        public static Mesh Build(List<(Mesh Mesh, Matrix4x4 Place, int SubMesh)> parts, DustCatalog catalog, System.Random random,
            out List<Vector3> places)
        {
            List<Surface> surfaces = parts.ConvertAll(part => new Surface(part.Mesh, part.Place, part.SubMesh));
            float metres = 0f;
            foreach (Surface surface in surfaces)
            {
                metres += surface.Area;
            }

            float apart = Mathf.Max(1f / Mathf.Max(catalog.FlakesPerMetre, 1f), metres / Mathf.Max(catalog.MostFlakes, 1));
            Squares squares = new();
            Mesh mesh = new() { name = "Dust Flakes", hideFlags = HideFlags.HideAndDontSave };
            List<int> ends = new();
            foreach (Surface surface in surfaces)
            {
                surface.Scatter(squares, apart, catalog.FlakeSize, random);
                ends.Add(squares.Count);
            }

            squares.Fill(mesh, ends);
            places = squares.Places;
            return mesh;
        }

        private sealed class Surface
        {
            private readonly List<Vector3> _vertices = new();
            private readonly List<Vector3> _normals = new();
            private readonly List<Vector2> _uvs = new();
            private readonly List<int> _triangles = new();

            public Surface(Mesh mesh, Matrix4x4 place, int subMesh)
            {
                if (!mesh.isReadable || mesh.GetTopology(subMesh) != MeshTopology.Triangles)
                {
                    return;
                }

                mesh.GetVertices(_vertices);
                mesh.GetNormals(_normals);
                mesh.GetUVs(0, _uvs);
                mesh.GetTriangles(_triangles, subMesh);
                for (int i = 0; i < _vertices.Count; i++)
                {
                    _vertices[i] = place.MultiplyPoint3x4(_vertices[i]);
                }

                for (int i = 0; i < _normals.Count; i++)
                {
                    _normals[i] = place.MultiplyVector(_normals[i]).normalized;
                }

                for (int i = 0; i < _triangles.Count; i += 3)
                {
                    Area += AreaOf(i);
                }
            }

            /// <summary>Square metres.</summary>
            public float Area { get; }

            /// <summary>One flake for every <paramref name="apart"/> square metres, wherever in it chance puts it.</summary>
            public void Scatter(Squares squares, float apart, Vector2 size, System.Random random)
            {
                float next = apart * Next(random);
                for (int i = 0; i < _triangles.Count; i += 3)
                {
                    for (next -= AreaOf(i); next < 0f; next += apart)
                    {
                        float b = Next(random);
                        float c = Next(random);
                        if (b + c > 1f)
                        {
                            b = 1f - b;
                            c = 1f - c;
                        }

                        float small = Next(random);
                        squares.Add(At(_vertices, i, b, c), _normals.Count > 0 ? At(_normals, i, b, c) : Vector3.up,
                            _uvs.Count > 0 ? _uvs[_triangles[i]] : Vector2.zero,
                            new Vector4(Next(random), Next(random), Next(random), Mathf.Lerp(size.x, size.y, small * small)));
                    }
                }
            }

            private static float Next(System.Random random) => (float)random.NextDouble();

            private float AreaOf(int triangle)
            {
                Vector3 a = _vertices[_triangles[triangle]];
                Vector3 b = _vertices[_triangles[triangle + 1]];
                Vector3 c = _vertices[_triangles[triangle + 2]];
                return Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            }

            private Vector3 At(List<Vector3> of, int triangle, float b, float c)
            {
                Vector3 a = of[_triangles[triangle]];
                return a + (of[_triangles[triangle + 1]] - a) * b + (of[_triangles[triangle + 2]] - a) * c;
            }
        }

        private sealed class Squares
        {
            private readonly List<Vector3> _vertices = new();
            private readonly List<Vector3> _normals = new();
            private readonly List<Vector4> _uvs = new();
            private readonly List<Vector4> _own = new();

            public List<Vector3> Places { get; } = new();

            public int Count => Places.Count;

            public void Add(Vector3 at, Vector3 normal, Vector2 uv, Vector4 own)
            {
                Places.Add(at);
                for (int corner = 0; corner < 4; corner++)
                {
                    _vertices.Add(at);
                    _normals.Add(normal);
                    _uvs.Add(new Vector4(uv.x, uv.y, corner is 1 or 2 ? 1f : -1f, corner >= 2 ? 1f : -1f));
                    _own.Add(own);
                }
            }

            /// <summary>Puts them in <paramref name="mesh"/>, a submesh up to each of <paramref name="ends"/>.</summary>
            public void Fill(Mesh mesh, List<int> ends)
            {
                mesh.indexFormat = _vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                mesh.SetUVs(1, _own);
                mesh.subMeshCount = ends.Count;
                int first = 0;
                for (int i = 0; i < ends.Count; i++)
                {
                    List<int> triangles = new((ends[i] - first) * 6);
                    for (int at = first * 4; at < ends[i] * 4; at += 4)
                    {
                        triangles.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
                    }

                    mesh.SetTriangles(triangles, i, false);
                    first = ends[i];
                }
            }
        }
    }
}
