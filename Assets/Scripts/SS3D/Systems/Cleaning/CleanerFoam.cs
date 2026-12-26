using System.Collections.Generic;
using Coimbra;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Server: one burst of cleaner foam spreading (cleaning.md §3). Each tile it reaches is cleaned as a mop cleans it,
    /// but left dry, and is slippery until the foam goes; who and what stands in it is washed (<see cref="CleanerWash"/>). The clients draw it with <see cref="CleanerFoamView"/>.
    /// </summary>
    public sealed class CleanerFoam : MonoBehaviour
    {
        /// <summary>Feet this far over or under the foam's floor (m) are not in it: another deck, or up on something.</summary>
        private const float Depth = 0.8f;

        /// <summary>Where foam lies, until when, and on what floor.</summary>
        [RoundScoped]
        private static readonly CellMap<(float Until, float Floor)> Slippery = new();

        [RoundScoped]
        private static readonly List<CleanerFoam> Live = new();

        private List<(TileCoord Tile, int Step)> _tiles;
        private float _floor;
        private float _began;
        private int _next;
        private float _washAt;

        /// <summary>Server: whether <paramref name="feet"/> stand in foam.</summary>
        public static bool Covers(Vector3 feet) =>
            Slippery.TryGetValue(TileMaps.TileUnder(feet), out (float Until, float Floor) foam)
            && Time.time < foam.Until && Mathf.Abs(feet.y - foam.Floor) < Depth;

        /// <summary>
        /// Server: foam from <paramref name="at"/>. Gives the tiles of the map it will cover, for the clients to draw
        /// (<see cref="CleanerFoamView.Play"/>); nothing where there is no floor to spread on.
        /// </summary>
        public static bool ServerBurst(Vector3 at, out float floor, out int mapId, out Vector2Int[] tiles, out byte[] steps, out byte[] walled)
        {
            mapId = TileMapRegistry.StationId;
            tiles = null;
            steps = null;
            walled = null;
            floor = 0f;
            if (!SubSystems.TryGet(out TileSubSystem tileSystem) || tileSystem.QueryService == null
                || !FloorLiquidGround.TryFloorUnder(at, out floor))
            {
                return false;
            }

            ITileQueryService query = tileSystem.QueryService;
            TileCoord middle = query.WorldToTile(at);
            mapId = middle.MapId;
            List<(TileCoord Tile, int Step)> spread = CleanerFoamRules.Spread(middle, CleanerFoamRules.Tiles,
                (tile, side) => CanSpread(query, tile, side));

            CleanerFoam foam = new GameObject(nameof(CleanerFoam)).AddComponent<CleanerFoam>();
            foam._tiles = spread;
            foam._floor = floor;
            foam._began = Time.time;

            tiles = new Vector2Int[spread.Count];
            steps = new byte[spread.Count];
            walled = new byte[spread.Count];
            for (int i = 0; i < spread.Count; i++)
            {
                tiles[i] = spread[i].Tile.Grid;
                steps[i] = (byte)Mathf.Min(spread[i].Step, byte.MaxValue);
                for (int side = 0; side < 4; side++)
                {
                    walled[i] |= (byte)(IsOpen(query, spread[i].Tile, side, out _) ? 0 : 1 << side);
                }
            }

            return true;
        }

        /// <summary>Walls and shut doors stop it as they stop a spill; it doesn't run out over space.</summary>
        private static bool CanSpread(ITileQueryService query, TileCoord tile, int side) =>
            IsOpen(query, tile, side, out FloorLiquidTileKind next) && next == FloorLiquidTileKind.Floor;

        private static bool IsOpen(ITileQueryService query, TileCoord tile, int side, out FloorLiquidTileKind kind)
        {
            bool ownFound = query.TryGetOccupancy(tile, out TileOccupancy own);
            bool nextFound = query.TryGetOccupancy(FloorLiquidTiles.Beside(tile, side), out TileOccupancy next);
            kind = FloorLiquidOccupancy.KindOf(nextFound, next);
            return FloorLiquidOccupancy.IsOpen(ownFound, own, nextFound, next, side);
        }

        private void OnEnable() => Live.Add(this);

        private void OnDisable() => Live.Remove(this);

        private void Update()
        {
            float age = Time.time - _began;
            while (_next < _tiles.Count && _tiles[_next].Step * CleanerFoamRules.SecondsPerTile <= age)
            {
                Cover(_tiles[_next].Tile, _began + (_tiles[_next].Step * CleanerFoamRules.SecondsPerTile) + CleanerFoamRules.LifeSeconds);
                _next++;
            }

            if (Time.time < _washAt)
            {
                return;
            }

            _washAt = Time.time + CleanerFoamRules.WashSeconds;
            bool lies = _next < _tiles.Count;
            for (int i = 0; i < _next; i++)
            {
                if (age < (_tiles[i].Step * CleanerFoamRules.SecondsPerTile) + CleanerFoamRules.LifeSeconds)
                {
                    CleanerWash.WashTile(_tiles[i].Tile, _floor, CleanerWash.FoamDepth, true);
                    lies = true;
                }
            }

            if (!lies)
            {
                gameObject.Dispose(true);
            }
        }

        private void Cover(TileCoord tile, float until)
        {
            Slippery[tile] = (until, _floor);
            Vector3 point = TileMaps.CentreOf(tile, _floor);
            FloorLitter.ServerClear(point);
            if (SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                liquids.ServerMop(point, 0f, null, 0f);
            }
        }

        /// <summary>
        /// Ends every foam (<see cref="Rounds.RoundMarks"/>): it would clean and trip people in the next round. Returns how
        /// many tiles it lay on.
        /// </summary>
        public static int Clear()
        {
            foreach (CleanerFoam foam in Live.ToArray())
            {
                if (foam != null)
                {
                    foam.enabled = false;
                    foam.gameObject.Dispose(true);
                }
            }

            Live.Clear();
            return Slippery.Clear();
        }

        [SessionReset(StateScope.Round)]
        private static int ForgetRound() => Clear();
    }
}
