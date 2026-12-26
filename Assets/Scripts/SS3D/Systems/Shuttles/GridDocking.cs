using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    public enum DockPhase
    {
        /// <summary>Whoever flies the grid places it.</summary>
        Free,

        /// <summary>Near its dock, moving into the exact fit.</summary>
        DrawnIn,

        /// <summary>In its place, not joined yet.</summary>
        Clamping,

        /// <summary>Joined: people and air pass the hatch.</summary>
        Docked,
    }

    public enum DockRefusal
    {
        None,

        /// <summary>It is docked, or on its way to a dock.</summary>
        NotFree,

        /// <summary>The hatch or the dock has no floor, isn't on its map, or another shuttle is joined there.</summary>
        NoPort,

        /// <summary>Too far from its place, or turned too far (<see cref="DockFit.InReach"/>).</summary>
        OutOfReach,

        /// <summary>Something is built where it would stand.</summary>
        Blocked,
    }

    /// <summary>
    /// Server: brings one grid into a dock and holds it there (Documents/design/shuttles.md §3). Drawing in starts at the
    /// speed the grid has, ends at rest in the exact fit, and then the clamps close for <see cref="ClampSeconds"/>. Anything
    /// built in the way before that ends it where it is. Pure C#.
    /// </summary>
    public sealed class GridDocking
    {
        public const float ClampSeconds = 2f;

        /// <summary>Its average speed on the way in: m/s, degrees per second.</summary>
        private const float DrawSpeed = 1f;
        private const float DrawTurnRate = 10f;
        private const float MinDrawSeconds = 0.5f;

        private readonly TileMapRegistry _maps;
        private readonly int _mapId;
        private readonly List<TileCoord> _blockers = new();
        private TileSeam _seam;
        private GridFrame _from;
        private GridFrame _place;
        private float _drawSeconds;
        private float _elapsed;
        private int _checkedVersion;

        public GridDocking(TileMapRegistry maps, int mapId)
        {
            _maps = maps;
            _mapId = mapId;
        }

        public DockPhase Phase { get; private set; }

        /// <summary>How long drawing in from <paramref name="from"/> and clamping take: what a timetable counts back from.</summary>
        public static float SecondsToDock(in GridFrame from, in GridFrame place) => DrawSeconds(from, place) + ClampSeconds;

        /// <summary>Starts for <paramref name="dock"/> on the station with the grid at <paramref name="from"/>, moving as that says.</summary>
        public DockRefusal TryStart(in GridFrame from, TileEdge hatch, TileEdge dock)
        {
            if (Phase != DockPhase.Free)
                return DockRefusal.NotFree;

            if (!IsPort(hatch, _mapId) || !IsPort(dock, TileMapRegistry.StationId))
                return DockRefusal.NoPort;

            _place = DockFit.Pose(hatch, dock);
            if (!DockFit.InReach(from, _place))
                return DockRefusal.OutOfReach;

            if (IsBlocked())
                return DockRefusal.Blocked;

            _seam = new TileSeam(hatch, dock);
            _from = from;
            _drawSeconds = DrawSeconds(from, _place);
            _elapsed = 0f;
            Phase = DockPhase.DrawnIn;
            return DockRefusal.None;
        }

        /// <summary>Where the grid is after another <paramref name="seconds"/>, unless it is <see cref="DockPhase.Free"/>.</summary>
        public GridFrame Step(float seconds)
        {
            _elapsed += seconds;
            GridFrame now = Phase == DockPhase.DrawnIn ? Draw(Mathf.Clamp01(_elapsed / _drawSeconds)) : _place;
            if (Phase == DockPhase.Docked)
                return now;

            bool clamped = Phase == DockPhase.Clamping && _elapsed >= ClampSeconds;
            if ((clamped || _maps.StructureVersion != _checkedVersion) && IsBlocked())
            {
                Phase = DockPhase.Free;
                return now;
            }

            if (Phase == DockPhase.DrawnIn && _elapsed >= _drawSeconds)
            {
                Phase = DockPhase.Clamping;
                _elapsed = 0f;
                return _place;
            }

            if (clamped)
            {
                // Both may have gone, or been taken, since the start.
                if (IsPort(_seam.A, _mapId) && IsPort(_seam.B, TileMapRegistry.StationId))
                {
                    _maps.Seams.Join(_seam);
                    Phase = DockPhase.Docked;
                }
                else
                {
                    Phase = DockPhase.Free;
                }
            }

            return now;
        }

        /// <summary>Lets go at once, in any phase: whoever flies the grid places it again.</summary>
        public void Release()
        {
            if (Phase == DockPhase.Docked)
                _maps.Seams.CutAll(_mapId);
            Phase = DockPhase.Free;
        }

        private static float DrawSeconds(in GridFrame from, in GridFrame place)
        {
            float metres = Vector3.Distance(from.Position, place.Position);
            float degrees = Mathf.Abs(Mathf.DeltaAngle(from.Yaw, place.Yaw));
            float seconds = Mathf.Max(MinDrawSeconds, metres / DrawSpeed, degrees / DrawTurnRate);

            // Coming in faster than the curve can lose, it would overshoot and come back.
            float speed = from.Velocity.magnitude;
            return speed * seconds > 3f * metres && metres > 0.1f ? Mathf.Max(MinDrawSeconds, 3f * metres / speed) : seconds;
        }

        /// <summary>A cubic from the pose and speed it had to rest in its place; <paramref name="t"/> is the share of the time.</summary>
        private GridFrame Draw(float t)
        {
            float left = (1f - t) * (1f - t);
            float share = 1f - (left * (1f + (2f * t)));
            float coast = _drawSeconds * t * left;
            float turn = Mathf.DeltaAngle(_from.Yaw, _place.Yaw);
            return t >= 1f
                ? _place
                : new GridFrame(Vector3.Lerp(_from.Position, _place.Position, share) + (_from.Velocity * coast),
                    _from.Yaw + (turn * share) + (_from.YawRate * coast));
        }

        private bool IsPort(TileEdge edge, int mapId) =>
            edge.Tile.MapId == mapId && TileHelper.IsCardinalDirection(edge.Outward) && _maps.TryGet(mapId, out TileMap map)
            && TileMapRegistry.HasFloor(map, new Vector3(edge.Tile.Grid.x, 0f, edge.Tile.Grid.y))
            && !_maps.Seams.TryCross(edge.Tile, edge.Outward, out _);

        private bool IsBlocked()
        {
            _checkedVersion = _maps.StructureVersion;
            if (_maps.TryGet(_mapId, out TileMap shuttle))
                DockFit.FindBlockers(_maps, shuttle, _place, _blockers);
            return _blockers.Count > 0;
        }
    }
}
