using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: liquid running off the floor into space is seen going, drawn the way a pool is (cleaning.md, Space; owner,
    /// 2026-12-11: "more like the tile one"). A pool on a tile that spills over a side
    /// (<see cref="FloorLiquidTileSnapshot.Spill"/>) runs on past it out over the void as a sheet of itself, in the same
    /// material and look, that thins, frays into tongues and is gone within <see cref="Reach"/>, two tiles out (owner,
    /// 2026-12-12: not stopping at the last tile with liquid on it), sinking a little as it goes, its streaks running outward (<see cref="FloorLiquidMeshJob"/>). Toward the side its level draws down, and its
    /// streaks run toward the edge (<see cref="Pull"/>) even where atmos blows no wind. All of it is only drawn: the
    /// server's run is its own. Burst calls the sheet's shape from the mesh job, so nothing here is managed.
    /// </summary>
    internal static class FloorLiquidOutflow
    {
        /// <summary>
        /// The most metres past its side a sheet runs before it is gone: short of the far side of the second tile out, the
        /// last a spilling tile's meshes reach (<see cref="IsUnderSheet"/>).
        /// </summary>
        public const float Reach = 1.9f;

        /// <summary>Tiles past its side a sheet runs over.</summary>
        public const int SheetTiles = 2;

        /// <summary>
        /// Metres past its side over which a sheet stops copying the pool's cell where it leaves the floor and takes its
        /// blob's there, which every chunk can read: the second tile out can't read the first's edge row.
        /// </summary>
        public static readonly float2 HandOver = new(0.25f, 0.8f);

        /// <summary>Metres past the ends of its side a sheet tapers away over, round the corners.</summary>
        public const float Taper = 0.25f;

        // Metres a second a sheet runs outward, for its streaks, on top of the pool's own run: the shader's are full from 0.5.
        private const float OutRun = 0.8f;

        // The shortest tongue, a share of the longest.
        private const float Shortest = 0.75f;

        // Metres a sheet has sunk by its end.
        private const float Sink = 0.1f;

        // The share of the way out over which a sheet takes on its skin and its outward run, so it goes on from the pool
        // without a step in depth or in its streaks.
        private const float Settle = 0.25f;

        // How many times the edge cut a sheet's skin stands, so it holds together until near its end and tears where its
        // streaks thin it.
        private const float Skin = 4f;

        // The share of its level a pool keeps where it leaves the floor, and the metres in over which it draws down to that.
        private const float BrinkLevel = 0.4f;
        private const float DrawDown = 0.6f;

        // Metres a second liquid on a tile is drawn running toward a side it spills over, for its streaks: full once it
        // holds this many litres over its film.
        private const float PullSpeed = 0.7f;
        private const float PullFullAt = 1f;

        /// <summary>
        /// Whether the tile <paramref name="offset"/> from a wet tile that spills over <paramref name="spill"/> lies under
        /// one of its sheets past the tiles round it: up to <see cref="SheetTiles"/> out, and one either side for its taper.
        /// </summary>
        public static bool IsUnderSheet(Vector2Int offset, byte spill)
        {
            for (int side = 0; side < 4; side++)
            {
                float2 toward = Toward(side);
                int outward = (int)math.round(offset.x * toward.x + offset.y * toward.y);
                int across = (int)math.round(offset.x * toward.y - offset.y * toward.x);
                if ((spill & (1 << side)) != 0 && outward >= 1 && outward <= SheetTiles && math.abs(across) <= 1)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Outward along world X and Z over a tile side: 0 +Z, 1 +X, 2 −Z, 3 −X.</summary>
        public static float2 Toward(int side) => side switch
        {
            0 => new float2(0f, 1f),
            1 => new float2(1f, 0f),
            2 => new float2(0f, -1f),
            _ => new float2(-1f, 0f),
        };

        /// <summary>
        /// How far past its side a sheet reaches at <paramref name="along"/>, a world position along the side, in tongues
        /// set by <paramref name="line"/>, where the side lies: sheets side by side along one edge run together.
        /// </summary>
        public static float TongueReach(float along, float line)
        {
            float phase = line * 2.3f;
            float wave = 0.6f * math.sin(along * 7f + phase) + 0.4f * math.sin(along * 17f + 2.1f * phase);
            return Reach * math.lerp(Shortest, 1f, 0.5f + 0.5f * wave);
        }

        /// <summary>
        /// Metres deep a sheet is a share <paramref name="share"/> of the way to its end, leaving the floor
        /// <paramref name="brink"/> deep, where an edge is cut below <paramref name="edgeCut"/>: the pool's depth thinning
        /// away, over a skin just past the cut that runs out near the end.
        /// </summary>
        public static float Depth(float brink, float share, float edgeCut)
        {
            float body = brink * (1f - share) * (1f - share);
            float skin = math.min(brink, edgeCut) * math.lerp(1f, Skin, math.smoothstep(0f, Settle, share))
                         * (1f - share * share * share * share);
            return math.max(body, skin);
        }

        /// <summary>Metres a second a sheet runs outward a share <paramref name="share"/> of the way to its end, on top of the pool's own run.</summary>
        public static float Outward(float share) => OutRun * math.smoothstep(0f, Settle, share);

        /// <summary>Metres a sheet has sunk a share <paramref name="share"/> of the way to its end.</summary>
        public static float Sunk(float share) => Sink * share * share;

        /// <summary>
        /// The share of its level a pool spilling over <paramref name="spill"/> keeps <paramref name="from"/> its tile's
        /// middle: all of it from <see cref="DrawDown"/> in, <see cref="BrinkLevel"/> where it leaves the floor.
        /// </summary>
        public static float DrawnDown(byte spill, float2 from)
        {
            float keep = 1f;
            keep *= (spill & 2) != 0 ? Down(0.5f - from.x) : 1f;
            keep *= (spill & 8) != 0 ? Down(0.5f + from.x) : 1f;
            keep *= (spill & 1) != 0 ? Down(0.5f - from.y) : 1f;
            keep *= (spill & 4) != 0 ? Down(0.5f + from.y) : 1f;
            return keep;
        }

        /// <summary>
        /// How fast liquid on a tile is drawn running toward the sides it spills into space over, in metres a second along
        /// world X and Z, so its streaks lead off the edge where no wind blows.
        /// </summary>
        internal static Vector2 Pull(FloorLiquidCatalog catalog, byte spill, float litres, float thickness)
        {
            float over = litres - catalog.FilmLitres * thickness;
            if (spill == 0 || over <= 0f)
            {
                return Vector2.zero;
            }

            float2 toward = float2.zero;
            for (int side = 0; side < 4; side++)
            {
                toward += (spill & (1 << side)) != 0 ? Toward(side) : float2.zero;
            }

            float2 pull = math.normalizesafe(toward) * (PullSpeed * Mathf.Clamp01(over / PullFullAt));
            return new Vector2(pull.x, pull.y);
        }

        private static float Down(float distance) => math.lerp(BrinkLevel, 1f, math.smoothstep(0f, DrawDown, distance));
    }
}
