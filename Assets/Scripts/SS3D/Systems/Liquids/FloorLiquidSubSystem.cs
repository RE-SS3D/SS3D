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

        // Steps between looks at the wet tiles' floors and edges (doors, walls, torn-up floors), and between their drying.
        private const int RecheckEvery = 5;

        private static readonly ProfilerMarker StepMarker = new(ProfilerCategory.Scripts, StepMarkerName);

        /// <summary>Wet tiles sent to clients so far, each to every observer: read by the performance run (Testing/performance/).</summary>
        internal static long SentTiles { get; private set; }

        private readonly List<FloorLiquidTileSnapshot> _changes = new();

        private FloorLiquidTiles _tiles;
        private TileFloorLiquidTerrain _terrain;
        private FloorLiquidHazards _hazards;
        private int _steps;

        private static SimulationChannel Channel => SimulationClock.GetOrCreate("liquids", FloorLiquidTiles.StepSeconds, true);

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
            _floating.Clear();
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
        }

        public override void OnStopClient()
        {
            FloorLiquidExaminer.Unregister();
            FloorLiquidView.Clear();
            FloorMarkView.Clear();
            FloatingLiquidView.Clear();
            base.OnStopClient();
        }

        /// <summary>
        /// Server: pours <paramref name="litres"/> of a reagent (<see cref="ReagentDefinition.Id"/>) on the floor tile under
        /// <paramref name="point"/>, lying round that point. False off the server, before the map is up, where there is no
        /// floor, or for a reagent that isn't known or is a gas.
        /// </summary>
        public bool ServerPour(Vector3 point, string reagentId, float litres)
        {
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            return kinds != null && kinds.TryGetKind(reagentId, out byte kind) && ServerPour(point, new FloorLiquidMix(kind, litres));
        }

        /// <summary>Server: as <see cref="ServerPour(Vector3, string, float)"/>, for a container's contents: its gases are lost.</summary>
        public bool ServerPour(Vector3 point, IReadOnlyList<MixtureEntry> contents)
        {
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            return kinds != null && ServerPour(point, kinds.MixOf(contents));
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
        /// Server: takes up to <paramref name="litres"/> of what is still wet on the floor tile under <paramref name="point"/>,
        /// in the share it's mixed, to go into a container: scooped up. What has dried there stays. Empty where nothing is wet.
        /// </summary>
        public FloorLiquidMix ServerScoop(Vector3 point, float litres)
        {
            return IsServerInitialized && TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem)
                ? tiles.Scoop(tileSystem.QueryService.WorldToTile(point), litres)
                : default;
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

        private bool ServerPour(Vector3 point, in FloorLiquidMix mix)
        {
            if (!IsServerInitialized || !TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem))
            {
                return false;
            }

            TileCoord tile = tileSystem.QueryService.WorldToTile(point);
            float floorY = FloorLiquidGround.TryFloorUnder(point, out float floor) ? floor : point.y;
            Vector2 at = new(point.x - tile.Grid.x, point.z - tile.Grid.y);
            return tiles.Pour(tile, at, floorY, mix);
        }

        private void TickServer()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            using ProfilerMarker.AutoScope scope = StepMarker.Auto();

            // The first liquid of a session may be the map's, and pouring it is what makes the tiles.
            SpillLoadedBalls();
            LandBalls();
            if (_tiles == null)
            {
                return;
            }

            if (++_steps % RecheckEvery == 0)
            {
                // The terrain remembers what it read until the map reports a change (TileFloorLiquidTerrain).
                _terrain.Remember();
                _tiles.Recheck();
                RecheckMarks();
                _terrain.Forget();
                _tiles.Age(RecheckEvery * FloorLiquidTiles.StepSeconds);
            }

            _tiles.Step();
            SpreadDeep();
            _hazards.Step(FloorLiquidTiles.StepSeconds);
            FindFloaters();
            if (_tiles.TakeChanges(_changes))
            {
                SentTiles += _changes.Count;
                ObserversSync(_changes.ToArray());
            }
        }

        // A lot of liquid spreads faster: a tile holding Fast Spread Litres over its film spreads again in the same step, twice
        // that a third time, and so on up to Most Spreads, so a flooded room let out runs out as a wave, not a slow wall.
        private void SpreadDeep()
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog == null || catalog.FastSpreadLitres <= 0f)
            {
                return;
            }

            for (int spread = 1; spread < catalog.MostSpreads; spread++)
            {
                if (!_tiles.Step(spread * catalog.FastSpreadLitres))
                {
                    return;
                }
            }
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
                FloorLiquidKinds kinds = FloorLiquidKinds.Current;
                if (catalog == null || kinds == null)
                {
                    return false;
                }

                _terrain = new TileFloorLiquidTerrain(tileSystem);
                _tiles = new FloorLiquidTiles(_terrain, kinds.Traits, catalog.FilmLitres, catalog.Flow,
                    catalog.WindFrom, catalog.WindPull);
                _hazards = new FloorLiquidHazards(_tiles, kinds);
            }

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
