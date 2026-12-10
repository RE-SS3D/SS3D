using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Tile;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Liquid on the station's floor tiles, owned by the server (<see cref="FloorLiquidTiles"/>): poured, stepped on the
    /// <c>liquids</c> clock and sent to every client as the wet tiles whenever they change, the last of which a client that
    /// joins later receives too. Clients draw it (<see cref="FloorLiquidView"/>).
    /// </summary>
    public sealed class FloorLiquidSubSystem : NetworkSubSystem
    {
        /// <summary>The marker on a server step, read by the performance run (Testing/performance/).</summary>
        internal const string StepMarkerName = "SS3D.Liquid.Step";

        // Steps between looks at the wet tiles' floors and edges (doors, walls, torn-up floors).
        private const int RecheckEvery = 5;

        private static readonly ProfilerMarker StepMarker = new(ProfilerCategory.Scripts, StepMarkerName);

        private FloorLiquidTiles _tiles;
        private bool _dirty;
        private int _steps;

        private static SimulationChannel Channel => SimulationClock.GetOrCreate("liquids", FloorLiquidTiles.StepSeconds, true);

        public override void OnStartServer()
        {
            base.OnStartServer();
            Channel.Subscribe(TickServer);
        }

        public override void OnStopServer()
        {
            Channel.Unsubscribe(TickServer);
            _tiles = null;
            _dirty = false;
            base.OnStopServer();
        }

        public override void OnStopClient()
        {
            FloorLiquidView.Clear();
            base.OnStopClient();
        }

        /// <summary>
        /// Server: pours <paramref name="litres"/> on the floor tile under <paramref name="point"/>, lying round that point.
        /// False off the server, before the map is up, or where there is no floor.
        /// </summary>
        public bool ServerPour(Vector3 point, float litres)
        {
            if (!IsServerInitialized || !TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem))
            {
                return false;
            }

            TileCoord tile = tileSystem.QueryService.WorldToTile(point);
            float floorY = FloorLiquidGround.TryFloorUnder(point, out float floor) ? floor : point.y;
            Vector2 at = new(point.x - tile.Grid.x, point.z - tile.Grid.y);
            bool poured = tiles.Pour(tile, at, floorY, litres);
            _dirty |= poured;
            return poured;
        }

        /// <summary>Server: litres on the floor tile under <paramref name="point"/>.</summary>
        public float ServerLitresAt(Vector3 point)
        {
            if (!IsServerInitialized || !TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem))
            {
                return 0f;
            }

            return tiles.LitresAt(tileSystem.QueryService.WorldToTile(point));
        }

        /// <summary>Server: dries every floor (a round's end).</summary>
        public void ServerClear()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _tiles?.Clear();
            _dirty = false;
            ObserversSync(System.Array.Empty<FloorLiquidTileSnapshot>());
        }

        private void TickServer()
        {
            if (!IsServerInitialized || _tiles == null)
            {
                return;
            }

            using ProfilerMarker.AutoScope scope = StepMarker.Auto();
            if (++_steps % RecheckEvery == 0)
            {
                _dirty |= _tiles.Recheck();
            }

            _dirty |= _tiles.Step();
            if (!_dirty)
            {
                return;
            }

            _dirty = false;
            ObserversSync(_tiles.Snapshot());
        }

        private bool TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem)
        {
            tiles = null;
            if (!SubSystems.TryGet(out tileSystem) || tileSystem.QueryService == null)
            {
                return false;
            }

            if (_tiles == null)
            {
                FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
                TileFloorLiquidTerrain terrain = new(tileSystem);
                _tiles = catalog != null
                    ? new FloorLiquidTiles(terrain, catalog.FilmLitres, catalog.Flow, catalog.WindFrom, catalog.WindPull)
                    : new FloorLiquidTiles(terrain, 1.2f, 0.12f);
            }

            tiles = _tiles;
            return true;
        }

        [ObserversRpc(BufferLast = true, RunLocally = true)]
        private void ObserversSync(FloorLiquidTileSnapshot[] tiles) => FloorLiquidView.Sync(tiles);
    }
}
