using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Liquids;
using Unity.Profiling;
using UnityEngine;
#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Liquid on the station's floor tiles, owned by the server (<see cref="FloorLiquidTiles"/>): reagents poured onto it,
    /// stepped and dried on the <c>liquids</c> clock. Every client is sent the tiles that changed, and one that joins all of
    /// them. Clients draw it (<see cref="FloorLiquidView"/>) and examine it (<see cref="FloorLiquidExaminer"/>).
    /// </summary>
    public sealed partial class FloorLiquidSubSystem : NetworkSubSystem
    {
        /// <summary>The marker on a server step, read by the performance run (Testing/performance/).</summary>
        internal const string StepMarkerName = "SS3D.Liquid.Step";

        // Steps between looks at a wet tile's floor and edges (doors, walls, torn-up floors), and between its drying. Each step
        // takes its share of the tiles, so a flood's aren't all done on one.
        private const int RecheckEvery = 5;

        private static readonly ProfilerMarker StepMarker = new(ProfilerCategory.Scripts, StepMarkerName);

        /// <summary>Wet tiles sent to clients so far, each to every observer: read by the performance run (Testing/performance/).</summary>
        internal static long SentTiles { get; private set; }

        private readonly List<FloorLiquidTileSnapshot> _changes = new();

        private FloorLiquidTiles _tiles;
        private FloorLiquidMoves _moves;

        /// <summary>Server: every move of liquid between the floor and another place, through the ledger.</summary>
        public FloorLiquidMoves Moves => _moves ??= new FloorLiquidMoves(this);

        /// <summary>Server: the tiles, once the map and atmos are up; null before.</summary>
        internal FloorLiquidTiles ServerTiles => IsServerInitialized && TryGetTiles(out FloorLiquidTiles tiles, out _) ? tiles : null;
        private TileFloorLiquidTerrain _terrain;
        private FloorLiquidHazards _hazards;
        private int _steps;

        // Client: the tiles whose arriving floors are watched (OnTileObjectArrived).
        private TileSubSystem _watchedTiles;

        private static SimulationChannel Channel => MatterTick.Liquids;

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            MapEditorLiquids.Current = this;
        }

        public override void OnStopNetwork()
        {
            if (ReferenceEquals(MapEditorLiquids.Current, this))
            {
                MapEditorLiquids.Current = null;
            }

            base.OnStopNetwork();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            Channel.Subscribe(TickServer);
        }

        public override void OnStopServer()
        {
            Channel.Unsubscribe(TickServer);
            _moves?.Unbind();
            _tiles?.Dispose();
            _tiles = null;
            _terrain?.StopWatching();
            _terrain = null;
            _hazards?.Dispose();
            _marks = null;
            ForgetBalls();
            base.OnStopServer();
        }

        public override void OnSpawnServer(NetworkConnection connection)
        {
            base.OnSpawnServer(connection);

            // What changes from here on reaches it as it does everyone; this is what lies there already.
            if (_tiles != null && _tiles.Count > 0)
            {
                TargetSyncAll(connection, _tiles.Snapshot());
            }

            if (_balls.Count > 0)
            {
                TargetSyncBalls(connection, _balls.Snapshot());
            }

            if (_marks != null && _marks.Count > 0)
            {
                TargetSyncMarks(connection, _marks.Snapshot(Time.time));
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            FloorLiquidExaminer.Register();
            if (SubSystems.TryGet(out _watchedTiles))
            {
                _watchedTiles.ClientPlacedObjectStarted += OnTileObjectArrived;
            }
        }

        public override void OnStopClient()
        {
            FloorLiquidExaminer.Unregister();
            if (_watchedTiles is not null)
            {
                _watchedTiles.ClientPlacedObjectStarted -= OnTileObjectArrived;
                _watchedTiles = null;
            }

            base.OnStopClient();
        }

        // The server sends a joiner the liquid at once, and floors only as they come within its area of interest: liquid
        // whose floor wasn't there yet found nothing to lie on.
        private static void OnTileObjectArrived(PlacedTileObject placed)
        {
            if (FloorLiquidGround.IsFloor(placed))
            {
                FloorLiquidMeshes.FloorArrived(placed.WorldOrigin);
            }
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

        /// <summary>
        /// Litres still wet on the floor tile under <paramref name="point"/>, which could be scooped up: the server's own count,
        /// or on a client what the server last sent.
        /// </summary>
        public float WetLitresAt(Vector3 point)
        {
            if (!IsServerInitialized)
            {
                return FloorLiquidView.TryGetAt(point, out FloorLiquidMix mix, out float dryness) ? mix.Total * (1f - dryness) : 0f;
            }

            if (!TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem))
            {
                return 0f;
            }

            TileCoord tile = tileSystem.QueryService.WorldToTile(point);
            return tiles.LitresAt(tile) * (1f - tiles.DrynessAt(tile));
        }

        /// <summary>Server: dries every floor (a round's end). The map keeps the liquid placed on it: an autosave is still to come.</summary>
        public void ServerClear()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _tiles?.Clear();
            _falling.Clear();
            ClearMarks();
            ObserversClear();
        }

        /// <summary>Server: lays <paramref name="mix"/> on the floor under <paramref name="point"/>: the liquids' own move, or a landed inbox.</summary>
        internal bool ServerPourMix(Vector3 point, in FloorLiquidMix mix, float kelvin = float.NaN)
        {
            if (!IsServerInitialized || !TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem))
            {
                return false;
            }

            TileCoord tile = tileSystem.QueryService.WorldToTile(point);
            float floorY = FloorLiquidGround.TryFloorUnder(point, out float floor) ? floor : point.y;
            Vector2 at = new(point.x - tile.Grid.x, point.z - tile.Grid.y);
            return tiles.Pour(tile, at, floorY, mix, kelvin);
        }

        private void TickServer()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            using ProfilerMarker.AutoScope scope = StepMarker.Auto();

            // Liquid lies on atmos's cells: until they are up, even the map's own liquid waits to land.
            if (!TryGetTiles(out FloorLiquidTiles tiles, out _) || tiles.Grid == null)
            {
                return;
            }

            using (FloorLiquidMarkers.Balls.Auto())
            {
                SpillLoadedBalls();
                LandBalls();
            }

            // Binds the floor to the ledger, so what dries, boils, burns and drains is booked (Decisions 68, 69).
            _ = Moves.Reservoirs;
            // One step in RecheckEvery is audited (Decision 81 (4)), from before the recheck drops what a lost floor held.
            int share = ++_steps % RecheckEvery;
            bool audited = share == 0
                && MatterAudit.Begin("SS3D.Liquids.Step", SubSystems.TryGet(out SubstancesSubSystem matter) ? matter.Ledger : null);
            using (FloorLiquidMarkers.Recheck.Auto())
            {
                // The terrain remembers what it read until the map reports a change (TileFloorLiquidTerrain).
                _terrain.Remember();
                _tiles.Recheck(share, RecheckEvery, _terrain.Reported);
                if (share == 0)
                {
                    RecheckMarks();
                }

                _terrain.Forget();
            }

            if (share == 0)
            {
                using (FloorLiquidMarkers.Age.Auto())
                {
                    _tiles.Age(RecheckEvery * FloorLiquidTiles.StepSeconds);
                }
            }

            _tiles.Step();
            using (FloorLiquidMarkers.Surge.Auto())
            {
                FloorLiquidSurge.Spread(_tiles);
            }

            using (FloorLiquidMarkers.Hazards.Auto())
            {
                _hazards.Step(FloorLiquidTiles.StepSeconds);
            }

            if (audited)
            {
                MatterAudit.End();
            }

            bool changed;
            using (FloorLiquidMarkers.Changes.Auto())
            {
                changed = _tiles.TakeChanges(_changes);
            }

            if (changed)
            {
                using ProfilerMarker.AutoScope send = FloorLiquidMarkers.Send.Auto();
                SentTiles += _changes.Count;
                ObserversSync(_changes.ToArray());
            }
        }

        internal bool TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem)
        {
            tiles = null;
            if (!SubSystems.TryGet(out tileSystem) || tileSystem.QueryService == null)
            {
                return false;
            }

            if (_tiles == null)
            {
                FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
                FloorLiquidKinds kinds = FloorLiquidKinds.Current;
                if (catalog == null || kinds == null)
                {
                    return false;
                }

                _terrain = new TileFloorLiquidTerrain(tileSystem);
                _tiles = new FloorLiquidTiles(_terrain, null, kinds.Traits, catalog.FilmLitres, catalog.Flow,
                    catalog.WindFrom, catalog.WindPull, kinds.HeatPerLitre);
                _hazards = new FloorLiquidHazards(_tiles, kinds);
            }

            _tiles.Grid = AtmosFloorLiquidGrid.OnCurrent(_tiles.Grid as AtmosFloorLiquidGrid);
            tiles = _tiles;
            return true;
        }

        [ObserversRpc]
        private void ObserversSync(FloorLiquidTileSnapshot[] tiles) => FloorLiquidView.Sync(tiles);

        [ObserversRpc]
        private void ObserversClear() => FloorLiquidView.Dry();

        [TargetRpc]
        private void TargetSyncAll(NetworkConnection connection, FloorLiquidTileSnapshot[] tiles)
        {
            FloorLiquidView.Dry();
            FloorLiquidView.Sync(tiles);
        }
    }
}
