using System;
using System.Collections.Generic;

namespace SS3D.Systems.Tile
{
    /// <summary>One side of a tile, looking out of it: where a hatch or a dock opens.</summary>
    public readonly struct TileEdge : IEquatable<TileEdge>
    {
        public TileEdge(TileCoord tile, Direction outward)
        {
            Tile = tile;
            Outward = outward;
        }

        public TileCoord Tile { get; }

        /// <summary>A cardinal direction of the tile's own map.</summary>
        public Direction Outward { get; }

        /// <summary>The next tile that way on the same map.</summary>
        public TileCoord Beyond
        {
            get
            {
                Tuple<int, int> step = TileHelper.ToCardinalVector(Outward);
                return Tile.Offset(step.Item1, step.Item2);
            }
        }

        public bool Equals(TileEdge other) => Tile == other.Tile && Outward == other.Outward;

        public override bool Equals(object obj) => obj is TileEdge other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Tile, Outward);

        public override string ToString() => $"{Tile} {Outward}";
    }

    /// <summary>Two tile edges of different maps that lie against each other: a docked shuttle's hatch and the station's dock.</summary>
    public readonly struct TileSeam
    {
        public TileSeam(TileEdge a, TileEdge b)
        {
            A = a;
            B = b;
        }

        public TileEdge A { get; }

        public TileEdge B { get; }
    }

    /// <summary>
    /// Where two maps are joined (Documents/plans/shuttle-grids.plan.md, decision 9). What goes from tile to tile asks here at
    /// the edge of one map: across a seam the next tile is the other map's, and the own map's tile there is shut off. What
    /// goes through the world (bodies, rays, sound) needs none of this.
    /// </summary>
    public sealed class TileSeams
    {
        private readonly List<TileSeam> _all = new();

        /// <summary>A seam was joined or cut; both its tiles have other neighbours now.</summary>
        public event Action<TileSeam> Changed;

        public IReadOnlyList<TileSeam> All => _all;

        public void Join(TileSeam seam)
        {
            if (TryCross(seam.A.Tile, seam.A.Outward, out _) || TryCross(seam.B.Tile, seam.B.Outward, out _))
                throw new InvalidOperationException($"{seam.A} or {seam.B} is joined already.");

            _all.Add(seam);
            Changed?.Invoke(seam);
        }

        /// <summary>Cuts every seam of map <paramref name="mapId"/>.</summary>
        public void CutAll(int mapId)
        {
            for (int i = _all.Count - 1; i >= 0; i--)
            {
                TileSeam seam = _all[i];
                if (seam.A.Tile.MapId != mapId && seam.B.Tile.MapId != mapId)
                    continue;

                _all.RemoveAt(i);
                Changed?.Invoke(seam);
            }
        }

        /// <summary>The other map's tile that is next to <paramref name="from"/> going <paramref name="direction"/>, where there is a seam.</summary>
        public bool TryCross(TileCoord from, Direction direction, out TileCoord to)
        {
            bool crosses = TryCross(new TileEdge(from, direction), out TileEdge across);
            to = across.Tile;
            return crosses;
        }

        /// <summary>The other map's edge that <paramref name="edge"/> lies against, where there is a seam: its tile, and the side of it one comes in by.</summary>
        public bool TryCross(TileEdge edge, out TileEdge to)
        {
            foreach (TileSeam seam in _all)
            {
                if (seam.A.Equals(edge) || seam.B.Equals(edge))
                {
                    to = seam.A.Equals(edge) ? seam.B : seam.A;
                    return true;
                }
            }

            to = default;
            return false;
        }

        /// <summary>Whether a seam shuts off the own map's next tile from <paramref name="from"/> going <paramref name="direction"/>, seen from either of the two.</summary>
        public bool Cuts(TileCoord from, Direction direction)
        {
            if (_all.Count == 0)
                return false;

            var edge = new TileEdge(from, direction);
            return TryCross(from, direction, out _) || TryCross(edge.Beyond, TileHelper.GetOpposite(direction), out _);
        }
    }
}
