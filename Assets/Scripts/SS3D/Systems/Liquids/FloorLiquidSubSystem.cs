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
        /// <paramref name="point"/>, lying round that point, at <paramref name="kelvin"/> or else the air's. False off the server,
        /// before the map is up, where there is no floor, or for a reagent that isn't known or is a gas.
        /// </summary>
        public bool ServerPour(Vector3 point, string reagentId, float litres, float kelvin = float.NaN)
        {
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            return kinds != null && kinds.TryGetKind(reagentId, out byte kind) && ServerPour(point, new FloorLiquidMix(kind, litres), kelvin);
        }

        /// <summary>Server: as <see cref="ServerPour(Vector3, string, float, float)"/>, for a container's contents: its gases are lost.</summary>
        public bool ServerPour(Vector3 point, IReadOnlyList<MixtureEntry> contents, float kelvin = float.NaN)
        {
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            return kinds != null && ServerPour(point, kinds.MixOf(contents), kelvin);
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

        private bool ServerPour(Vector3 point, in FloorLiquidMix mix, float kelvin = float.NaN)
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

            if (++_steps % RecheckEvery == 0)
            {
                using (FloorLiquidMarkers.Recheck.Auto())
                {
                    // The terrain remembers what it read until the map reports a change (TileFloorLiquidTerrain).
                    _terrain.Remember();
                    _tiles.Recheck();
                    RecheckMarks();
                    _terrain.Forget();
                }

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
