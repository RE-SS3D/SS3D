using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// The body of a burst of cleaner foam (<see cref="CleanerFoamView"/>): heaps of smooth puffs from the knee to the hip, each
    /// a few big ones with little ones over them. They puff up as the foam reaches their tile, and slump into the sheet under them
    /// before that goes. Drawn many at a time with <c>SS3D/Station Foam</c>.
    /// </summary>
    internal sealed class CleanerFoamHeaps
    {
        /// <summary>Metres a heap stands at its lowest and its highest, and the share of that left where the foam ends on open floor.</summary>
        internal const float Lowest = 0.35f;
        internal const float Highest = 0.95f;
        private const float AtEdge = 0.3f;

        // Lumps along a tile's side, and their radii (m).
        private const int BigAlong = 3;
        private const int SmallAlong = 5;
        private static readonly Vector2 BigRadius = new(0.32f, 0.46f);
        private static readonly Vector2 SmallRadius = new(0.07f, 0.25f);

        // Metres from a tile's middle a lump's side may reach: a wall's drawn face, and where the foam ends on open floor.
        private const float ToWall = 0.78f;
        private const float ToFloor = 0.56f;

        // Seconds a lump puffs up in, after up to how many more; and slumps in, over the last ones of the foam on its tile.
        private const float PuffSeconds = 0.4f;
        private const float PuffSpread = 0.3f;
        private const float SlumpSeconds = 0.9f;
        private static readonly Vector2 SlumpFrom = new(3f, 1.3f);

        // The small lumps come this much after the big ones they lie on, and go as much before them.
        private const float Later = 0.12f;

        // As many as one instanced draw takes.
        private const int Batch = 1000;

        private static readonly int FloorId = Shader.PropertyToID("_FloorY");
        private static readonly Vector2Int[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

        private readonly Mesh _round = Ball(2);
        private readonly Mesh _rough = Ball(1);
        private readonly List<Lump> _big;
        private readonly List<Lump> _small;
        private readonly Matrix4x4[] _bigAt;
        private readonly Matrix4x4[] _smallAt;
        private readonly float _allUp;
        private readonly Bounds _bounds;
        private RenderParams _render;
        private readonly float _deck;
        private int _bigCount;
        private int _smallCount;
        private bool _still;

        /// <summary>Foam on a floor at <paramref name="floor"/> in the world, <paramref name="deck"/> in the map's own coordinates.</summary>
        public CleanerFoamHeaps(Material material, Bounds bounds, float floor, float deck, Vector2Int[] tiles, byte[] steps, byte[] walled)
        {
            _deck = deck;
            _bounds = bounds;
            (_big, _small) = Heap(tiles, steps, walled);
            _bigAt = new Matrix4x4[_big.Count];
            _smallAt = new Matrix4x4[_small.Count];
            _allUp = Mathf.Max(LastUp(_big), LastUp(_small));
            MaterialPropertyBlock block = new();
            block.SetFloat(FloorId, floor);
            _render = new RenderParams(material) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true };
        }

        /// <summary>A lump of foam: its middle (y over the floor), its half sizes, and when it puffs up and slumps.</summary>
        internal struct Lump
        {
            public Vector3 At;
            public Vector3 Half;
            public float Puffs;
            public float Slumps;
        }

        public void Draw(float age, MapFrame frame)
        {
            // Between puffing up and slumping they lie still, but for the shader's stirring and a deck that moves.
            bool still = frame.IsWorld && age > _allUp && age < CleanerFoamRules.LifeSeconds - SlumpFrom.x - Later;
            if (!still || !_still)
            {
                _bigCount = Fill(_big, _bigAt, age, frame.Matrix);
                _smallCount = Fill(_small, _smallAt, age, frame.Matrix);
                _still = still;
            }

            _render.worldBounds = frame.ToWorld(_bounds);
            Draw(_round, _bigAt, _bigCount);
            Draw(_rough, _smallAt, _smallCount);
        }

        public void Dispose()
        {
            _round.Dispose(true);
            _rough.Dispose(true);
        }

        /// <summary>The lumps over <paramref name="tiles"/> (see <see cref="CleanerFoamView.Play"/>), the same on every client.</summary>
        internal static (List<Lump> Big, List<Lump> Small) Heap(Vector2Int[] tiles, byte[] steps, byte[] walled)
        {
            HashSet<Vector2Int> foaming = new(tiles);
            Dictionary<Vector2Int, int> first = new(tiles.Length);
            List<Lump> big = new(tiles.Length * BigAlong * BigAlong);
            List<Lump> small = new(tiles.Length * SmallAlong * SmallAlong);
            for (int i = 0; i < tiles.Length; i++)
            {
                first[tiles[i]] = big.Count;
                for (int n = 0; n < BigAlong * BigAlong; n++)
                {
                    float radius = Mathf.Lerp(BigRadius.x, BigRadius.y, Hash(tiles[i], n, 2));
                    Vector2 at = Place(tiles[i], n, BigAlong, radius, walled[i], foaming, out float inside);
                    float top = Mathf.Lerp(Lowest, Highest, Mounds(at)) * Mathf.Lerp(AtEdge, 1f, inside);
                    float half = Mathf.Max(Mathf.Min(radius * 0.8f, top), top * 0.55f);
                    big.Add(Made(at, top - half, new Vector3(radius, half, radius), steps[i], Hash(tiles[i], n, 3), 0f));
                }
            }

            for (int i = 0; i < tiles.Length; i++)
            {
                for (int n = 0; n < SmallAlong * SmallAlong; n++)
                {
                    // Few big ones and many little ones.
                    float size = Hash(tiles[i], n, 6);
                    float radius = Mathf.Lerp(SmallRadius.x, SmallRadius.y, size * size);
                    Vector2 at = Place(tiles[i], n + 50, SmallAlong, radius, walled[i], foaming, out _);
                    float top = TopAt(at, tiles[i], first, big);
                    small.Add(Made(at, top - (radius * 0.2f), new Vector3(radius, radius * 0.9f, radius), steps[i], Hash(tiles[i], n, 7), Later));
                }
            }

            return (big, small);
        }

        private static Lump Made(Vector2 at, float y, Vector3 half, byte step, float chance, float later) => new()
        {
            At = new Vector3(at.x, y, at.y),
            Half = half,
            Puffs = (step * CleanerFoamRules.SecondsPerTile) + later + (chance * PuffSpread),
            Slumps = (step * CleanerFoamRules.SecondsPerTile) + CleanerFoamRules.LifeSeconds - Mathf.Lerp(SlumpFrom.x, SlumpFrom.y, chance) - later,
        };

        // Somewhere in its own part of the tile, no further than a wall or the foam's end lets it; and how far inside the foam's
        // end that is, 0 to 1.
        private static Vector2 Place(Vector2Int tile, int n, int along, float radius, byte walled, HashSet<Vector2Int> foaming, out float inside)
        {
            int cell = n % 50;
            Vector2 off = (new Vector2((cell % along) + Hash(tile, n, 0), (cell / along) + Hash(tile, n, 1)) / along) - (Vector2.one * 0.5f);
            inside = 1f;
            for (int side = 0; side < Sides.Length; side++)
            {
                if (foaming.Contains(tile + Sides[side]))
                {
                    continue;
                }

                bool wall = (walled & (1 << side)) != 0;
                float over = Vector2.Dot(off, Sides[side]) + radius - (wall ? ToWall : ToFloor);
                off -= (Vector2)Sides[side] * Mathf.Max(0f, over);
                inside = wall ? inside : Mathf.Min(inside, Mathf.InverseLerp(0.5f, -0.4f, Vector2.Dot(off, Sides[side])));
            }

            return tile + off;
        }

        // How high the big lumps stand at a place.
        private static float TopAt(Vector2 at, Vector2Int tile, Dictionary<Vector2Int, int> first, List<Lump> big)
        {
            float top = 0f;
            for (int beside = 0; beside < 9; beside++)
            {
                if (!first.TryGetValue(tile + new Vector2Int((beside % 3) - 1, (beside / 3) - 1), out int from))
                {
                    continue;
                }

                for (int i = from; i < from + (BigAlong * BigAlong); i++)
                {
                    Lump lump = big[i];
                    float away = (at - new Vector2(lump.At.x, lump.At.z)).sqrMagnitude / (lump.Half.x * lump.Half.x);
                    top = away < 1f ? Mathf.Max(top, lump.At.y + (lump.Half.y * Mathf.Sqrt(1f - away))) : top;
                }
            }

            return top;
        }

        // Rolling mounds over the floor, 0 to 1.
        private static float Mounds(Vector2 at) =>
            Mathf.Clamp01((Mathf.PerlinNoise((at.x * 0.8f) + 113.7f, (at.y * 0.8f) + 71.3f) * 0.75f)
                + (Mathf.PerlinNoise((at.x * 2.3f) + 37.1f, (at.y * 2.3f) + 219.9f) * 0.45f) - 0.1f);

        private static float Hash(Vector2Int tile, int n, int salt) =>
            Mathf.Repeat(Mathf.Sin((tile.x * 12.99f) + (tile.y * 78.23f) + (n * 37.72f) + (salt * 9.17f)) * 4375.85f, 1f);

        // A ball of radius 1: an icosahedron, each face cut in four so many times.
        private static Mesh Ball(int cuts)
        {
            const float g = 1.618034f;
            List<Vector3> points = new()
            {
                new(-1, g, 0), new(1, g, 0), new(-1, -g, 0), new(1, -g, 0), new(0, -1, g), new(0, 1, g),
                new(0, -1, -g), new(0, 1, -g), new(g, 0, -1), new(g, 0, 1), new(-g, 0, -1), new(-g, 0, 1),
            };
            List<int> faces = new()
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            for (int cut = 0; cut < cuts; cut++)
            {
                Dictionary<(int, int), int> middles = new();
                List<int> finer = new(faces.Count * 4);
                for (int i = 0; i < faces.Count; i += 3)
                {
                    int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                    int ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
                    finer.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }

                faces = finer;

                int Middle(int a, int b)
                {
                    (int, int) edge = (Mathf.Min(a, b), Mathf.Max(a, b));
                    if (!middles.TryGetValue(edge, out int middle))
                    {
                        middle = points.Count;
                        middles.Add(edge, middle);
                        points.Add((points[a].normalized + points[b].normalized) * 0.5f);
                    }

                    return middle;
                }
            }

            for (int i = 0; i < points.Count; i++)
            {
                points[i] = points[i].normalized;
            }

            Mesh mesh = new() { name = nameof(CleanerFoamHeaps), hideFlags = HideFlags.DontSave };
            mesh.SetVertices(points);
            mesh.SetNormals(points);
            mesh.SetTriangles(faces, 0);
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static float LastUp(List<Lump> lumps)
        {
            float last = 0f;
            foreach (Lump lump in lumps)
            {
                last = Mathf.Max(last, lump.Puffs + PuffSeconds);
            }

            return last;
        }

        // Where each lump is and how big, those that show; how many.
        private int Fill(List<Lump> lumps, Matrix4x4[] into, float age, Matrix4x4 map)
        {
            int count = 0;
            foreach (Lump lump in lumps)
            {
                float puff = Mathf.Clamp01((age - lump.Puffs) / PuffSeconds);
                float left = 1f - Mathf.SmoothStep(0f, 1f, (age - lump.Slumps) / SlumpSeconds);
                if (puff <= 0f || left <= 0.01f)
                {
                    continue;
                }

                // Puffing up, it swells a little past its size; slumping, it sinks faster than it narrows.
                float swell = 1f - ((1f - puff) * (1f - puff)) + (0.35f * Mathf.Sin(puff * Mathf.PI) * puff);
                float tall = swell * left;
                float wide = swell * Mathf.Sqrt(left);
                into[count++] = map * Matrix4x4.TRS(new Vector3(lump.At.x, _deck + (lump.At.y * tall), lump.At.z), Quaternion.identity,
                    new Vector3(lump.Half.x * wide, lump.Half.y * tall, lump.Half.z * wide));
            }

            return count;
        }

        private void Draw(Mesh mesh, Matrix4x4[] at, int count)
        {
            for (int from = 0; from < count; from += Batch)
            {
                Graphics.RenderMeshInstanced(_render, mesh, 0, at, Mathf.Min(Batch, count - from), from);
            }
        }
    }
}
