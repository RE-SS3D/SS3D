using System;
using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// A thin, lumpy sheet of liquid over floor tiles, which each comes and goes at its own time: what a client sees lie there
    /// while cleaner foam or a spray works. Drawn with the floor liquids' own material (<c>SS3D/Station Liquid</c>) as one mesh
    /// of its own: it is no reagent on the floor, only a look. Owned by who draws it, who disposes of it.
    /// </summary>
    internal sealed class LiquidSheet : IDisposable
    {
        private const float RebuildSeconds = 1f / 30f;

        /// <summary>Mesh cells to a metre, and how far over the floor it is drawn (m).</summary>
        private const int CellsPerMetre = 8;
        private const float Lift = 0.004f;

        /// <summary>How much steeper than it is its surface is lit, so its blobs show round.</summary>
        private const float Steeper = 3f;

        /// <summary>Metres between its blobs' middles, about, and how wide the smallest and the widest are (their radius).</summary>
        private const float BlobSpacing = 0.42f;
        private static readonly Vector2 BlobRadius = new(0.22f, 0.42f);

        /// <summary>
        /// Metres from a tile's middle it reaches: past the tile's edge to a wall's drawn face, over a tile beside it that is
        /// covered too, and short of the edge where nothing stops it.
        /// </summary>
        private static readonly Vector2 ToWall = new(0.74f, 0.82f);
        private static readonly Vector2 ToCovered = new(0.5f, 1f);
        private static readonly Vector2 ToFloor = new(0.1f, 0.58f);

        // How tight the shine on its blobs is and how much light it takes: broader and easier than on still water, as goo.
        private const float ShinePower = 220f;
        private const float ShineCut = 0.3f;

        private static readonly int GlossPowerId = Shader.PropertyToID("_GlossPower");
        private static readonly int GlintPowerId = Shader.PropertyToID("_GlintPower");
        private static readonly int HighlightCutId = Shader.PropertyToID("_HighlightCut");

        private static readonly Vector2Int[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

        private readonly Look _look;
        private readonly float _floor;
        private readonly float[] _starts;
        private readonly float[] _left;
        private readonly float _grown;
        private readonly float _firstEnds = float.PositiveInfinity;
        private readonly Vector2[] _reaches = new Vector2[4];
        private readonly List<Point> _points = new();
        private readonly Dictionary<Vector2Int, int> _index = new();
        private readonly Dictionary<Vector2Int, (Vector2 Middle, float Radius)> _blobs = new();
        private readonly Mesh _mesh;
        private RenderParams _render;
        private readonly float[] _depths;
        private readonly Vector3[] _positions;
        private readonly Vector3[] _normals;
        private readonly Vector4[] _data;
        private readonly Vector4[] _surface;
        private readonly Vector4[] _bits;
        private readonly Vector4[] _marks;
        private float _built = float.NegativeInfinity;

        /// <summary>A corner of the mesh, and the covered tiles that reach it.</summary>
        private struct Point
        {
            public Vector2Int At;
            public float Dome;
            public List<(int Tile, float Share)> Reached;
        }

        /// <summary>
        /// Its colours between its blobs, on them and along its thin edge; how deep it lies between them and how much deeper in
        /// them (m, together under 3 cm, from where the shader draws water one looks down into); and how long each tile takes to
        /// come, lies from when it starts, and takes of that to go (s).
        /// </summary>
        internal struct Look
        {
            public Color Between;
            public Color Blob;
            public Color Thin;
            public float Depth;
            public float BlobDepth;
            public float GrowSeconds;
            public float LifeSeconds;
            public float FadeSeconds;
        }

        /// <summary>
        /// Lies over <paramref name="tiles"/>, each from its <paramref name="starts"/> (s); <paramref name="walled"/> has a bit for
        /// each side of a tile that a wall or shut door stops it at (0 +Z, 1 +X, 2 -Z, 3 -X), null for none.
        /// </summary>
        public LiquidSheet(Material material, in Look look, float floor, Vector2Int[] tiles, float[] starts, byte[] walled)
        {
            _look = look;
            _floor = floor;
            _starts = starts;
            _left = new float[tiles.Length];
            HashSet<Vector2Int> covered = new(tiles);
            for (int i = 0; i < tiles.Length; i++)
            {
                _grown = Mathf.Max(_grown, starts[i] + look.GrowSeconds);
                Gone = Mathf.Max(Gone, starts[i] + look.LifeSeconds);
                _firstEnds = Mathf.Min(_firstEnds, starts[i] + look.LifeSeconds);
                Reach(i, tiles[i], walled != null ? walled[i] : (byte)0, covered);
            }

            int count = _points.Count;
            _depths = new float[count];
            _positions = new Vector3[count];
            _normals = new Vector3[count];
            _data = new Vector4[count];
            _surface = new Vector4[count];
            _bits = new Vector4[count];
            _marks = new Vector4[count];
            Vector4[] deep = new Vector4[count];
            Vector4[] thin = new Vector4[count];
            for (int i = 0; i < count; i++)
            {
                deep[i] = Color.Lerp(look.Between.linear, look.Blob.linear, _points[i].Dome);
                thin[i] = look.Thin.linear;
            }

            _mesh = new Mesh { name = nameof(LiquidSheet), hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
            Build(0f);
            _mesh.SetUVs(1, deep);
            _mesh.SetUVs(2, thin);
            _mesh.SetTriangles(Triangles(), 0, false);

            Bounds bounds = new(new Vector3(tiles[0].x, floor, tiles[0].y), Vector3.zero);
            foreach (Vector2Int tile in tiles)
            {
                bounds.Encapsulate(new Vector3(tile.x, floor, tile.y));
            }

            bounds.Expand(2f);
            _mesh.bounds = bounds;
            MaterialPropertyBlock shine = new();
            shine.SetFloat(GlossPowerId, ShinePower);
            shine.SetFloat(GlintPowerId, ShinePower);
            shine.SetFloat(HighlightCutId, ShineCut);
            _render = new RenderParams(material)
            {
                matProps = shine,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
            };
        }

        /// <summary>When the last of it is gone (s).</summary>
        public float Gone { get; }

        /// <summary>The box round it, on the map its tiles are of.</summary>
        public Bounds Bounds => _mesh.bounds;

        /// <summary>Draws it this frame, <paramref name="age"/> seconds on, where the map its tiles are of is now.</summary>
        public void Draw(float age, MapFrame frame)
        {
            // It lies still between running out and the first of it going.
            bool moves = _built < _grown || age > _firstEnds - _look.FadeSeconds;
            if (moves && age - _built >= RebuildSeconds)
            {
                Build(age);
            }

            _render.worldBounds = frame.ToWorld(_mesh.bounds);
            Graphics.RenderMesh(_render, _mesh, 0, frame.Matrix);
        }

        public void Dispose()
        {
            if (_mesh != null)
            {
                _mesh.Dispose(true);
            }
        }

        // The points of the mesh a tile's liquid reaches, and how much of it.
        private void Reach(int tile, Vector2Int at, byte walled, HashSet<Vector2Int> covered)
        {
            for (int side = 0; side < Sides.Length; side++)
            {
                _reaches[side] = covered.Contains(at + Sides[side]) ? ToCovered : (walled & (1 << side)) != 0 ? ToWall : ToFloor;
            }

            for (int z = -CellsPerMetre; z <= CellsPerMetre; z++)
            {
                for (int x = -CellsPerMetre; x <= CellsPerMetre; x++)
                {
                    Vector2 off = new Vector2(x, z) / CellsPerMetre;
                    float share = 1f;
                    for (int side = 0; side < Sides.Length && share > 0f; side++)
                    {
                        share *= 1f - Mathf.InverseLerp(_reaches[side].x, _reaches[side].y, Vector2.Dot(off, Sides[side]));
                    }

                    if (share <= 0f)
                    {
                        continue;
                    }

                    Vector2Int corner = (at * CellsPerMetre) + new Vector2Int(x, z);
                    if (!_index.TryGetValue(corner, out int index))
                    {
                        index = _points.Count;
                        _index.Add(corner, index);
                        _points.Add(new Point
                        {
                            At = corner,
                            Dome = DomeAt((Vector2)corner / CellsPerMetre),
                            Reached = new List<(int Tile, float Share)>(4),
                        });
                    }

                    _points[index].Reached.Add((tile, share));
                }
            }
        }

        private List<int> Triangles()
        {
            List<int> triangles = new(_points.Count * 6);
            for (int i = 0; i < _points.Count; i++)
            {
                Vector2Int at = _points[i].At;
                if (_index.TryGetValue(at + Vector2Int.right, out int right) && _index.TryGetValue(at + Vector2Int.up, out int up)
                    && _index.TryGetValue(at + Vector2Int.one, out int far))
                {
                    triangles.Add(i);
                    triangles.Add(up);
                    triangles.Add(far);
                    triangles.Add(i);
                    triangles.Add(far);
                    triangles.Add(right);
                }
            }

            return triangles;
        }

        private void Build(float age)
        {
            _built = age;
            for (int i = 0; i < _starts.Length; i++)
            {
                _left[i] = Mathf.Clamp01((_starts[i] + _look.LifeSeconds - age) / _look.FadeSeconds);
            }

            for (int i = 0; i < _points.Count; i++)
            {
                Point point = _points[i];
                float here = 0f;
                foreach ((int tile, float share) in point.Reached)
                {
                    // Its outline runs round its blobs, not along the tiles, and going, it goes from between them first.
                    float come = share * Mathf.SmoothStep(0f, 1f, (age - _starts[tile]) / _look.GrowSeconds);
                    come = Mathf.Clamp01((come * 1.7f) - (0.7f * (1f - point.Dome)));
                    here = Mathf.Max(here, come * Mathf.Clamp01((_left[tile] * 2f) - (1f - point.Dome)));
                }

                _depths[i] = Mathf.SmoothStep(0f, 1f, here) * (_look.Depth + (_look.BlobDepth * point.Dome));
            }

            const float slope = CellsPerMetre * Steeper * 0.5f;
            for (int i = 0; i < _points.Count; i++)
            {
                Vector2Int at = _points[i].At;
                float depth = _depths[i];
                _positions[i] = new Vector3((float)at.x / CellsPerMetre, _floor + Lift + depth, (float)at.y / CellsPerMetre);
                _normals[i] = new Vector3((DepthAt(at + Vector2Int.left) - DepthAt(at + Vector2Int.right)) * slope, 1f,
                    (DepthAt(at + Vector2Int.down) - DepthAt(at + Vector2Int.up)) * slope).normalized;

                // As FloorLiquidVertex: the depth; its shine; how whole it lies; its bubbles.
                _data[i] = new Vector4(depth, 0f, 0f, 0f);
                _surface[i] = new Vector4(1f, 0f, 0f, 1f);
                _bits[i] = new Vector4(0f, 1f, 0f, 0f);
                _marks[i] = new Vector4(0f, 0.6f, 0f, 0f);
            }

            _mesh.SetVertices(_positions);
            _mesh.SetNormals(_normals);
            _mesh.SetUVs(0, _data);
            _mesh.SetUVs(3, _surface);
            _mesh.SetUVs(4, _bits);
            _mesh.SetUVs(5, _marks);
        }

        // How far up a blob a place on the floor lies: 1 at a blob's middle, 0 between them.
        private float DomeAt(Vector2 at)
        {
            Vector2Int cell = Vector2Int.FloorToInt(at / BlobSpacing);
            float dome = 0f;
            for (int z = -1; z <= 1; z++)
            {
                for (int x = -1; x <= 1; x++)
                {
                    Vector2Int beside = cell + new Vector2Int(x, z);
                    if (!_blobs.TryGetValue(beside, out (Vector2 Middle, float Radius) blob))
                    {
                        blob = ((beside + new Vector2(Hash(beside, 0f), Hash(beside, 1f))) * BlobSpacing, Mathf.Lerp(BlobRadius.x, BlobRadius.y, Hash(beside, 2f)));
                        _blobs.Add(beside, blob);
                    }

                    dome = Mathf.Max(dome, 1f - ((at - blob.Middle).sqrMagnitude / (blob.Radius * blob.Radius)));
                }
            }

            return dome;
        }

        private static float Hash(Vector2Int cell, float salt) =>
            Mathf.Repeat(Mathf.Sin((cell.x * 12.99f) + (cell.y * 78.23f) + (salt * 37.7f)) * 4375.85f, 1f);

        private float DepthAt(Vector2Int at) => _index.TryGetValue(at, out int index) ? _depths[index] : 0f;
    }
}
