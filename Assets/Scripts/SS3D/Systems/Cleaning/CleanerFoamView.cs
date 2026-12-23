using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Liquids;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// What a client sees of a burst of cleaner foam: heaps of green bubbles (<see cref="CleanerFoamHeaps"/>) over one sheet of
    /// bubbling liquid, which runs out over the tiles from where the grenade was, up to the walls, then shrinks into puddles and
    /// is gone, as it came: from the middle outward. The sheet is drawn with the floor liquids' own material (<c>SS3D/Station Liquid</c>), as one mesh of its own: it
    /// is no reagent on the floor, only a look.
    /// </summary>
    public sealed class CleanerFoamView : MonoBehaviour
    {
        private const float GrowSeconds = 0.5f;
        private const float FadeSeconds = 2f;
        private const float RebuildSeconds = 1f / 30f;

        /// <summary>
        /// Mesh cells to a metre, how deep the foam lies between its blobs and how much deeper in them, and how far over the
        /// floor it is drawn (m). Together under 3 cm, from where the shader draws water one looks down into.
        /// </summary>
        private const int CellsPerMetre = 8;
        private const float Depth = 0.008f;
        private const float BlobDepth = 0.017f;
        private const float Lift = 0.004f;

        /// <summary>How much steeper than it is its surface is lit, so its blobs show round.</summary>
        private const float Steeper = 3f;

        /// <summary>Metres between its blobs' middles, about, and how wide the smallest and the widest are (their radius).</summary>
        private const float BlobSpacing = 0.42f;
        private static readonly Vector2 BlobRadius = new(0.22f, 0.42f);

        /// <summary>
        /// Metres from a tile's middle its foam reaches: past the tile's edge to a wall's drawn face, over a tile beside it that
        /// foams too, and short of the edge where nothing stops it.
        /// </summary>
        private static readonly Vector2 ToWall = new(0.74f, 0.82f);
        private static readonly Vector2 ToFoam = new(0.5f, 1f);
        private static readonly Vector2 ToFloor = new(0.1f, 0.58f);

        // The green /tg/'s foam sprite takes from the space cleaner in it, as the puffs over it: darker between the blobs, lighter
        // on them and along its thin edge.
        private static readonly Color Between = new(0.42f, 0.7f, 0.4f, 0.92f);
        private static readonly Color Blob = new(0.56f, 0.84f, 0.52f, 0.95f);
        private static readonly Color Thin = new(0.66f, 0.92f, 0.62f, 0.75f);

        // How tight the shine on its blobs is and how much light it takes: broader and easier than on still water, as goo.
        private const float ShinePower = 220f;
        private const float ShineCut = 0.3f;

        private static readonly int GlossPowerId = Shader.PropertyToID("_GlossPower");
        private static readonly int GlintPowerId = Shader.PropertyToID("_GlintPower");
        private static readonly int HighlightCutId = Shader.PropertyToID("_HighlightCut");

        private static readonly Vector2Int[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

        private readonly Vector2[] _reaches = new Vector2[4];
        private readonly List<Point> _points = new();
        private readonly Dictionary<Vector2Int, int> _index = new();
        private readonly Dictionary<Vector2Int, (Vector2 Middle, float Radius)> _blobs = new();

        private CleanerFoamHeaps _heaps;
        private Mesh _mesh;
        private RenderParams _render;
        private float[] _starts;
        private float[] _left;
        private float _gone;
        private float[] _depths;
        private Vector3[] _positions;
        private Vector3[] _normals;
        private Vector4[] _data;
        private Vector4[] _surface;
        private Vector4[] _bits;
        private Vector4[] _marks;
        private float _floor;
        private float _grown;
        private float _age;
        private float _built = float.NegativeInfinity;
        private Vector2Int[] _tiles;
        private float _washAt;

        /// <summary>A corner of the mesh, and the foaming tiles that reach it.</summary>
        private struct Point
        {
            public Vector2Int At;
            public float Dome;
            public List<(int Tile, float Share)> Reached;
        }

        /// <summary>
        /// Foam over <paramref name="tiles"/>, each <paramref name="steps"/> tiles out from the burst; <paramref name="walled"/>
        /// has a bit for each side of a tile that a wall or shut door stops it at (0 +Z, 1 +X, 2 -Z, 3 -X).
        /// </summary>
        public static void Play(float floor, Vector2Int[] tiles, byte[] steps, byte[] walled)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (tiles == null || tiles.Length == 0 || catalog == null || catalog.Material == null
                || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return;
            }

            CleanerFoamView view = new GameObject(nameof(CleanerFoamView)).AddComponent<CleanerFoamView>();
            view.Lay(catalog.Material, floor, tiles, steps, walled);
            if (catalog.FoamMaterial != null)
            {
                view._heaps = new CleanerFoamHeaps(catalog.FoamMaterial, view._render.worldBounds, floor, tiles, steps, walled);
            }
        }

        private void Lay(Material material, float floor, Vector2Int[] tiles, byte[] steps, byte[] walled)
        {
            _floor = floor;
            _tiles = tiles;
            _starts = new float[tiles.Length];
            _left = new float[tiles.Length];
            HashSet<Vector2Int> foaming = new(tiles);
            for (int i = 0; i < tiles.Length; i++)
            {
                _starts[i] = steps[i] * CleanerFoamRules.SecondsPerTile;
                _grown = Mathf.Max(_grown, _starts[i] + GrowSeconds);
                _gone = Mathf.Max(_gone, _starts[i] + CleanerFoamRules.LifeSeconds);
                Reach(i, tiles[i], walled[i], foaming);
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
                deep[i] = Color.Lerp(Between.linear, Blob.linear, _points[i].Dome);
                thin[i] = Thin.linear;
            }

            _mesh = new Mesh { name = nameof(CleanerFoamView), hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
            Build();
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
                worldBounds = bounds,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
            };
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= _gone)
            {
                gameObject.Dispose(true);
                return;
            }

            WashOffBlood();

            // It lies still between running out and the first of it going.
            bool moves = _built < _grown || _age > CleanerFoamRules.LifeSeconds - FadeSeconds;
            if (moves && _age - _built >= RebuildSeconds)
            {
                Build();
            }

            Graphics.RenderMesh(_render, _mesh, 0, Matrix4x4.identity);
            _heaps?.Draw(_age);
        }

        private void WashOffBlood()
        {
            if (_age < _washAt)
            {
                return;
            }

            _washAt = _age + FoamBath.Every;
            for (int i = 0; i < _tiles.Length; i++)
            {
                if (_age >= _starts[i] && _age < _starts[i] + CleanerFoamRules.LifeSeconds)
                {
                    FoamBath.ClientWash(_tiles[i], _floor);
                }
            }
        }

        private void OnDestroy()
        {
            _heaps?.Dispose();
            if (_mesh != null)
            {
                _mesh.Dispose(true);
            }
        }

        // The points of the mesh a tile's foam reaches, and how much of it.
        private void Reach(int tile, Vector2Int at, byte walled, HashSet<Vector2Int> foaming)
        {
            for (int side = 0; side < Sides.Length; side++)
            {
                _reaches[side] = foaming.Contains(at + Sides[side]) ? ToFoam : (walled & (1 << side)) != 0 ? ToWall : ToFloor;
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

        private void Build()
        {
            _built = _age;
            for (int i = 0; i < _starts.Length; i++)
            {
                _left[i] = Mathf.Clamp01((_starts[i] + CleanerFoamRules.LifeSeconds - _age) / FadeSeconds);
            }

            for (int i = 0; i < _points.Count; i++)
            {
                Point point = _points[i];
                float here = 0f;
                foreach ((int tile, float share) in point.Reached)
                {
                    // Its outline runs round its blobs, not along the tiles, and going, it goes from between them first.
                    float come = share * Mathf.SmoothStep(0f, 1f, (_age - _starts[tile]) / GrowSeconds);
                    come = Mathf.Clamp01((come * 1.7f) - (0.7f * (1f - point.Dome)));
                    here = Mathf.Max(here, come * Mathf.Clamp01((_left[tile] * 2f) - (1f - point.Dome)));
                }

                _depths[i] = Mathf.SmoothStep(0f, 1f, here) * (Depth + (BlobDepth * point.Dome));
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
