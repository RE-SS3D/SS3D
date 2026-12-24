using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// A place as it is sent and kept: on a shuttle's hull it is relative to the shuttle, so it means the same spot on a peer
    /// that draws the shuttle elsewhere, and later, when it has flown on. Anywhere else it is a place in the world.
    /// </summary>
    public struct GridPoint
    {
        /// <summary>The grid it is on, or <see cref="ShuttleGrid.NoGrid"/>.</summary>
        public ushort Grid;

        public Vector3 Position;

        /// <summary>Where it is in the world now. Not finite when this peer doesn't have the grid, which every RPC refuses.</summary>
        public readonly Vector3 World =>
            Grid == ShuttleGrid.NoGrid ? Position
            : ShuttleGrid.TryGet(Grid, out ShuttleGrid grid) ? grid.Shown.PointToWorld(Position)
            : Vector3.positiveInfinity;

        /// <summary>On the hull <paramref name="world"/> is over or beside, its outer face too.</summary>
        public static GridPoint At(Vector3 world) =>
            ShuttleGrid.TryGet((ushort)MapPoint.Near(world).Tile.MapId, out ShuttleGrid grid)
                ? new GridPoint { Grid = grid.Id, Position = grid.Shown.PointToLocal(world) }
                : new GridPoint { Position = world };

        public static implicit operator Vector3(GridPoint point) => point.World;
    }
}
