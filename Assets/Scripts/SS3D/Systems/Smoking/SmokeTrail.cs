using System.Collections.Generic;
using System.Runtime.InteropServices;
using SS3D.Systems.Atmospherics.Visualization;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// The stream of smoke off one tip: a line of points that leave it one after another and go with the air, drawn as a smooth
    /// curve of a few threads winding round each other (<c>TobaccoTrail.shader</c>).
    /// </summary>
    internal sealed class SmokeTrail
    {
        private const int MostPoints = 70;
        private const float PointSeconds = 0.045f;
        private const float PointLife = 2.9f;
        private const float RiseSpeed = 0.34f;

        // Half its thickness, metres, off the tip and at its end.
        private const float ThinWidth = 0.0026f;
        private const float WideWidth = 0.036f;

        /// <summary>The share of its life by which its threads, one at the ember, have come apart.</summary>
        private const float PartedBy = 0.3f;

        /// <summary>A piece of curve longer than this many widths is cut into shorter straight ones.</summary>
        private const float WidthsAPiece = 2f;
        private const int MostCuts = 4;

        private const MeshUpdateFlags Quiet =
            MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
        };

        // A faint veil with brighter threads in it.
        private static readonly Thread[] Threads =
        {
            new(1.2f, 0.5f, 0.45f, 3.1f),
            new(0.46f, 2.3f, 0.8f, 17.7f),
            new(0.55f, 2.1f, 0.65f, 41.3f),
        };

        private readonly List<Point> _points = new(MostPoints);
        private readonly Cut[] _last = new Cut[Threads.Length];
        private readonly Vertex[] _vertices = new Vertex[MostPoints * MostCuts * Threads.Length * 4];
        private readonly ushort[] _indices = new ushort[MostPoints * MostCuts * Threads.Length * 6];
        private readonly float _scale;
        private int _vertexCount;
        private int _indexCount;
        private int _windTurn;
        private float _sincePoint;
        private float _smoulder;
        private Vector3 _tip;
        private bool _smouldered;
        private bool _wasSmouldering;

        /// <param name="scale">1 for a cigarette.</param>
        public SmokeTrail(float scale)
        {
            _scale = scale;
            Mesh = new Mesh { name = "TobaccoTrail", hideFlags = HideFlags.HideAndDontSave };
            Mesh.MarkDynamic();
            Mesh.SetVertexBufferParams(_vertices.Length, Layout);
            Mesh.SetIndexBufferParams(_indices.Length, IndexFormat.UInt16);
        }

        public Mesh Mesh { get; }

        /// <summary>None of it is left in the air.</summary>
        public bool IsGone => _points.Count == 0;

        private readonly struct Thread
        {
            /// <summary>In the stream's widths: its own, and how far it strays from the middle.</summary>
            public readonly float Width;
            public readonly float Strays;
            public readonly float Thickness;
            public readonly float Seed;

            public Thread(float width, float strays, float thickness, float seed)
            {
                Width = width;
                Strays = strays;
                Thickness = thickness;
                Seed = seed;
            }
        }

        private struct Point
        {
            public Vector3 At;
            public Vector3 Velocity;
            public Vector3 Wind;
            public float Age;
            public float Amount;
            public float Metres;
            public bool Joins;

            /// <summary>For drawing: the way the curve runs through it, and how thick the smoke is.</summary>
            public Vector3 Along;
            public float Thickness;
        }

        /// <summary>A thread where one of its straight pieces ends and the next begins.</summary>
        private struct Cut
        {
            public Vector3 At;
            public float Width;
            public float Thickness;
            public float Metres;
            public float Age;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            public Vector3 From;
            public Vector3 To;
            public Vector3 Corner;
            public Vector4 Body;
            public Vector4 Run;
        }

        /// <summary>Smoke comes off the tip this frame, <paramref name="amount"/> 1 left alone.</summary>
        public void Smoulder(Vector3 tip, float amount)
        {
            _tip = tip;
            _smoulder = amount;
            _smouldered = true;
        }

        public void Step(float deltaTime, float clock, SmokeStirrers stirrers)
        {
            _windTurn = (_windTurn + 1) % 8;
            for (int i = _points.Count - 1; i >= 0; i--)
            {
                Point point = _points[i];
                if (i == _points.Count - 1 && _smouldered && _wasSmouldering)
                {
                    // The newest one stays on the tip until the next is made, so the stream never comes off it.
                    point.At = _tip;
                    point.Metres = i > 0 ? _points[i - 1].Metres + Vector3.Distance(_points[i - 1].At, _tip) : 0f;
                    _points[i] = point;
                    continue;
                }

                point.Age += deltaTime;
                if (point.Age >= PointLife)
                {
                    _points.RemoveAt(i);
                    continue;
                }

                if (i % 8 == _windTurn)
                {
                    AtmosAtlasWind.TrySampleAt(point.At, out point.Wind);
                }

                // Straight as a thread off the tip, then it begins to curl.
                float curl = Mathf.SmoothStep(0f, 1f, point.Age * 0.9f);
                Vector3 eddy = SmokeAir.Eddy(point.At, clock) * (0.36f * curl);

                // The eddies carry it sideways; ones that stopped its climb would fold it onto itself.
                eddy.y *= 0.3f;
                Vector3 air = point.Wind + (Vector3.up * RiseSpeed) + eddy;
                point.Velocity = Vector3.Lerp(point.Velocity, air, 1f - Mathf.Exp(-5f * deltaTime));
                Vector3 before = point.At;
                point.At += point.Velocity * deltaTime;
                if (point.Age > 0.1f)
                {
                    stirrers.Stir(before, ref point.At, ref point.Velocity, deltaTime);
                }

                _points[i] = point;
            }

            _sincePoint += deltaTime;
            if (_smouldered && _smoulder > 0.01f && _sincePoint >= PointSeconds && _points.Count < MostPoints)
            {
                _sincePoint = 0f;
                float metres = _points.Count > 0 ? _points[^1].Metres + Vector3.Distance(_points[^1].At, _tip) : 0f;
                _points.Add(new Point
                {
                    At = _tip, Velocity = Vector3.up * (RiseSpeed * 0.7f), Amount = _smoulder, Metres = metres, Joins = _wasSmouldering,
                });
                _wasSmouldering = true;
            }
            else if (!_smouldered)
            {
                _wasSmouldering = false;
            }

            _smouldered = false;
        }

        /// <summary>Fills the mesh with the stream as it is now, and widens <paramref name="bounds"/> to hold it.</summary>
        public void Draw(ref Bounds bounds)
        {
            _vertexCount = 0;
            _indexCount = 0;
            for (int i = 0; i < _points.Count; i++)
            {
                bounds.Encapsulate(_points[i].At);
                Shape(i);
            }

            bool goesOn = false;
            for (int i = 1; i < _points.Count; i++)
            {
                float length = Vector3.Distance(_points[i - 1].At, _points[i].At);
                bool isDrawn = _points[i].Joins && length > 1e-4f;
                if (isDrawn)
                {
                    AddCurve(_points[i - 1], _points[i], length, goesOn);
                }

                goesOn = isDrawn;
            }

            Mesh.SetVertexBufferData(_vertices, 0, 0, _vertexCount, 0, Quiet);
            Mesh.SetIndexBufferData(_indices, 0, 0, _indexCount, Quiet);
            Mesh.subMeshCount = 1;
            Mesh.SetSubMesh(0, new SubMeshDescriptor(0, _indexCount) { bounds = bounds, vertexCount = _vertexCount }, Quiet);
            Mesh.bounds = bounds;
        }

        private void Shape(int index)
        {
            Point point = _points[index];
            bool isJoinedBack = index > 0 && point.Joins;
            bool isJoined = index + 1 < _points.Count && _points[index + 1].Joins;
            Vector3 last = isJoinedBack ? _points[index - 1].At : point.At;
            Vector3 next = isJoined ? _points[index + 1].At : point.At;
            float metres = Vector3.Distance(last, point.At) + Vector3.Distance(point.At, next);
            point.Along = metres > 1e-5f ? (next - last) / metres : Vector3.up;

            // Pulled long, as behind someone walking, the same smoke is thinner. It thins out at a loose end, never at the tip.
            float steps = (isJoinedBack ? 1f : 0f) + (isJoined ? 1f : 0f);
            float stretched = steps > 0f ? metres / steps / (PointSeconds * RiseSpeed) : 1f;
            bool isOnTip = _wasSmouldering && index == _points.Count - 1;
            point.Thickness = isJoinedBack && (isJoined || isOnTip)
                ? point.Amount * Mathf.Pow(1f - (point.Age / PointLife), 1.3f) / Mathf.Max(1f, Mathf.Sqrt(stretched))
                : 0f;
            _points[index] = point;
        }

        /// <summary>
        /// The smooth curve between two points, every thread of it, in as many straight pieces as its bends need;
        /// <paramref name="goesOn"/> from the one added just before.
        /// </summary>
        private void AddCurve(in Point from, in Point to, float length, bool goesOn)
        {
            float thinnest = WidthAt(Mathf.Min(from.Age, to.Age) / PointLife);
            int cuts = Mathf.Clamp(Mathf.CeilToInt(length / (thinnest * WidthsAPiece)), 1, MostCuts);
            for (int cut = goesOn ? 1 : 0; cut <= cuts; cut++)
            {
                float way = cut / (float)cuts;
                float square = way * way;
                float cube = square * way;
                Vector3 middle = (from.At * ((2f * cube) - (3f * square) + 1f)) + (to.At * ((3f * square) - (2f * cube)))
                    + (from.Along * ((cube - (2f * square) + way) * length)) + (to.Along * ((cube - square) * length));
                float metres = Mathf.Lerp(from.Metres, to.Metres, way);
                float share = Mathf.Lerp(from.Age, to.Age, way) / PointLife;
                float thickness = Mathf.Lerp(from.Thickness, to.Thickness, way);
                float width = WidthAt(share);
                float parted = width * Mathf.SmoothStep(0f, 1f, share / PartedBy);
                for (int i = 0; i < Threads.Length; i++)
                {
                    Thread thread = Threads[i];
                    Cut next = new()
                    {
                        At = middle + (Stray(metres, share, thread.Seed) * (parted * thread.Strays)),
                        Width = width * thread.Width,
                        Thickness = thickness * thread.Thickness,
                        Metres = metres,
                        Age = share,
                    };
                    if (cut > 0)
                    {
                        AddPiece(_last[i], next, thread.Seed);
                    }

                    _last[i] = next;
                }
            }
        }

        private void AddPiece(in Cut from, in Cut to, float seed)
        {
            if (from.Thickness + to.Thickness < 0.004f)
            {
                return;
            }

            int first = _vertexCount;
            for (int corner = 0; corner < 4; corner++)
            {
                _vertices[_vertexCount++] = new Vertex
                {
                    From = from.At,
                    To = to.At,
                    Corner = new Vector3(corner is 1 or 2 ? 1f : -1f, corner >= 2 ? 1f : -1f, seed),
                    Body = new Vector4(from.Width, to.Width, from.Thickness, to.Thickness),
                    Run = new Vector4(from.Metres, to.Metres, from.Age, to.Age),
                };
            }

            _indices[_indexCount++] = (ushort)first;
            _indices[_indexCount++] = (ushort)(first + 1);
            _indices[_indexCount++] = (ushort)(first + 2);
            _indices[_indexCount++] = (ushort)first;
            _indices[_indexCount++] = (ushort)(first + 2);
            _indices[_indexCount++] = (ushort)(first + 3);
        }

        private float WidthAt(float share) => Mathf.Lerp(ThinWidth, WideWidth, Mathf.Pow(share, 1.1f)) * _scale;

        /// <summary>
        /// Where a thread is off the stream's middle, about -1 to 1: it drifts with no pattern along the smoke, and slowly as the
        /// smoke ages.
        /// </summary>
        private static Vector3 Stray(float metres, float share, float seed)
        {
            float along = metres * 6f;
            float aged = share * 1.4f;
            return new Vector3(
                Mathf.PerlinNoise(along + seed, aged + seed) - 0.5f,
                (Mathf.PerlinNoise(along + seed + 60f, aged + seed) - 0.5f) * 0.6f,
                Mathf.PerlinNoise(along + seed + 120f, aged + seed) - 0.5f) * 2f;
        }
    }
}
