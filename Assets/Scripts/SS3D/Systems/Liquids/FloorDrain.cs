#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// A drain in the floor (liquids.md, Drains): liquid on its tile runs away down it, and the liquid on the floor round it,
    /// up to two tiles off and with nothing shut between, runs to it as if the wind blew it there, film and all.
    /// </summary>
    public sealed class FloorDrain : NetworkBehaviour
    {
        /// <summary>Litres a second a drain takes off its tile.</summary>
        public const float LitresPerSecond = 2f;

        // The wind it pulls with, in metres per second, a tile off and less by PullFall for each tile further, out to PullReach
        // tiles: over the liquids' WindFrom, so it runs a third to half a metre a second.
        private const float PullWind = 1.6f;
        private const float PullFall = 0.4f;
        private const float PullReach = 2.5f;

        // Drains by tile, and how many stand there.
        private static readonly Dictionary<TileCoord, int> Drains = new();

        private TileCoord _tile;
        private bool _isDraining;

        /// <summary>Server: the tiles with a drain.</summary>
        internal static IReadOnlyCollection<TileCoord> ServerTiles => Drains.Keys;

        /// <summary>
        /// Server: the wind the drains round a tile pull its liquid with, in metres per second (x along +X, y along +Z): toward
        /// each drain in reach that it is open toward. None on a drain's own tile.
        /// </summary>
        internal static Vector2 PullAt(TileCoord tile, IFloorLiquidTerrain terrain)
        {
            Vector2 pull = Vector2.zero;
            foreach (TileCoord drain in Drains.Keys)
            {
                pull += PullFrom(drain, tile, terrain);
            }

            return pull;
        }

        /// <summary>Tiles from a drain, along each axis, that its pull may reach.</summary>
        internal const int ReachTiles = (int)PullReach;

        /// <summary>Server: the pull of one drain on a tile's liquid (<see cref="PullAt"/>).</summary>
        internal static Vector2 PullFrom(TileCoord drain, TileCoord tile, IFloorLiquidTerrain terrain)
        {
            Vector2 toward = drain.Grid - tile.Grid;
            float distance = toward.magnitude;
            if (drain.MapId != tile.MapId || distance <= 0f || distance > PullReach)
            {
                return Vector2.zero;
            }

            int side = Mathf.Abs(toward.x) >= Mathf.Abs(toward.y) ? (toward.x > 0f ? 1 : 3) : (toward.y > 0f ? 0 : 2);
            return terrain.IsOpen(tile, side) ? toward / distance * (PullWind - PullFall * (distance - 1f)) : Vector2.zero;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.QueryService == null)
            {
                return;
            }

            _tile = tiles.QueryService.WorldToTile(transform.position);
            ServerAdd(_tile);
            _isDraining = true;
        }

        public override void OnStopServer()
        {
            if (_isDraining)
            {
                ServerRemove(_tile);
            }

            _isDraining = false;
            base.OnStopServer();
        }

        /// <summary>Server: a drain stands on <paramref name="tile"/> from now on (one spawned; tests).</summary>
        internal static void ServerAdd(TileCoord tile)
        {
            Drains.TryGetValue(tile, out int count);
            Drains[tile] = count + 1;
        }

        /// <summary>Server: one drain on <paramref name="tile"/> is gone.</summary>
        internal static void ServerRemove(TileCoord tile)
        {
            if (!Drains.TryGetValue(tile, out int count))
            {
                return;
            }

            if (count > 1)
            {
                Drains[tile] = count - 1;
            }
            else
            {
                Drains.Remove(tile);
            }
        }

        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Drains.Count;
            Drains.Clear();
            return found;
        }
    }
}
