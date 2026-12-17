using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Substances;
using SS3D.Systems.Supermatter;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace EditorTests.Supermatter
{
    /// <summary>
    /// A supermatter engine on the real atmos grid: a sealed 3×3 chamber with the crystal in the middle and
    /// combustion on, and a cooling loop of heat-exchange pipes out in space. A pump draws chamber gas into
    /// the loop at one corner, a filter takes plasma and O₂ out of the loop, a freezer works on the loop, and a
    /// vent returns the loop's gas above its standing charge at the opposite corner (the /tg/ layout, plan
    /// decision 55). Each device is its model's rule applied directly, so the test needs no prefabs.
    /// </summary>
    internal sealed class SupermatterEngineRig : IDisposable
    {
        internal const int ChamberSize = 3;

        /// <summary>A volume pump at its default 500 L/s on a 2500 L tile moves a fifth of the tile a second.</summary>
        internal const float PumpShareOfCellPerSecond = 0.2f;

        private static readonly float[] SpecificHeats = BuildSpecificHeats();

        private readonly int _gasCount = AtmosConstants.DefaultGasCount;
        private readonly SupermatterTurfExchange _exchange = new();
        private readonly float[] _scratch = new float[AtmosConstants.DefaultGasCount];
        private readonly GasReactionStage _reactions = new();
        private readonly RecipeTable _recipes;
        private readonly AtmosLedgerSite _cells;
        private float _pendingCrystalSeconds;

        internal SupermatterEngineRig(List<GameObject> instantiated, int heatExchangeSegments, float chamberNitrogen, float loopNitrogen,
            bool coolInSpace = true)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            Turf = AtmosTestFixtures.CreateSealedRoomSimulation(context, ChamberSize, out int mapId);
            _cells = AtmosTestFixtures.Ledgered(Turf);
            ReagentRegistry reagents = AssetDatabase.LoadAssetAtPath<ReagentRegistry>("Assets/Content/Systems/Substances/CoreReagentRegistry.asset");
            _recipes = new RecipeTable(reagents, reagents.Recipes);
            Crystal = AtmosTestFixtures.InteriorCoord(mapId, ChamberSize);
            Intake = new TileCoord(mapId, 1, 1);
            Outlet = new TileCoord(mapId, ChamberSize, ChamberSize);
            ForEachChamberCell(coord => Turf.HoldCell(coord, Moles(nitrogen: chamberNitrogen), AtmosConstants.StandardTemperature));

            // The loop runs well outside the simulated chunk, which counts as open space.
            var pipes = new PlacedTileObject[heatExchangeSegments];
            for (int i = 0; i < heatExchangeSegments; i++)
                pipes[i] = CreateHeatExchangePipe(instantiated, context.Map, new Vector2Int(40 + i, 40));

            foreach (PlacedTileObject pipe in pipes)
                context.Map.AdjacencyEngine.QueueCascadeFrom(pipe);
            context.Map.AdjacencyEngine.ProcessQueue();

            var registry = new GasPipeNetworkRegistry(_gasCount, SpecificHeats);
            registry.RebuildAll(context.Map);
            Assert.IsTrue(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(pipes[0]), out GasPipeNetworkId loopId, out GasPipeNetworkRecord loop));
            LoopId = loopId;
            Loop = loop;
            Assert.AreEqual(heatExchangeSegments, Loop.HeatExchangeSegments.Count, "the loop is one run");
            // The same volume, as if the loop were laid with plain pipes or the exchangers were cut off.
            if (!coolInSpace)
                Loop.HeatExchangeSegments.Clear();
            Loop.Moles[AtmosConstants.Nitrogen.Value] = loopNitrogen;
            Loop.Temperature = AtmosConstants.StandardTemperature;
            LoopCharge = loopNitrogen;

            Pipes = new AtmosPipeSimulation(registry, _cells, _gasCount, new AtmosPipeObserver(context.Map, registry));
        }

        internal AtmosSimulation Turf { get; }

        internal AtmosPipeSimulation Pipes { get; }

        internal GasPipeNetworkRecord Loop { get; }

        internal GasPipeNetworkId LoopId { get; }

        internal TileCoord Crystal { get; }

        internal TileCoord Intake { get; }

        internal TileCoord Outlet { get; }

        internal SupermatterModel Model { get; } = new();

        /// <summary>Moles the loop keeps standing; the vent returns what's above this.</summary>
        internal float LoopCharge { get; set; }

        /// <summary>Emitters keep power at this many MeV; 0 leaves it to decay.</summary>
        internal float EmitterHoldMeV { get; set; }

        internal bool PumpOn { get; set; } = true;

        /// <summary>The vent that returns the loop's gas; off, what the pump takes in stays in the loop.</summary>
        internal bool ReturnOn { get; set; } = true;

        internal bool FilterOn { get; set; } = true;

        internal bool FreezerOn { get; set; } = true;

        internal float FreezerTarget { get; set; } = AtmosThermomachine.MinTargetTemperature;

        internal float SecondsRun { get; private set; }

        internal float WasteFiltered { get; private set; }

        /// <summary>Runs <paramref name="seconds"/> of game time, stopping early once <paramref name="stop"/> holds.</summary>
        internal void Run(float seconds, Func<SupermatterEngineRig, bool> stop = null)
        {
            int ticks = Mathf.RoundToInt(seconds / AtmosConstants.TickInterval);
            for (int i = 0; i < ticks; i++)
            {
                Tick();
                if (stop != null && stop(this))
                    return;
            }
        }

        internal void Tick()
        {
            const float dt = AtmosConstants.TickInterval;
            Turf.Tick(dt);

            // The crystal steps every half second of atmos time; emitter shots top it back up before each.
            _pendingCrystalSeconds += dt;
            while (_pendingCrystalSeconds >= SupermatterConstants.StepSeconds)
            {
                _pendingCrystalSeconds -= SupermatterConstants.StepSeconds;
                if (EmitterHoldMeV > Model.InternalEnergy)
                    Model.AddExternalPower(EmitterHoldMeV - Model.InternalEnergy);

                _exchange.Step(_cells, Crystal, Model);
            }

            if (PumpOn)
                PumpIntoLoop(dt);

            if (FilterOn)
                FilterLoop();

            if (FreezerOn)
            {
                float capacity = Loop.GetHeatCapacity(SpecificHeats, _gasCount);
                Pipes.AddHeat(Loop, AtmosThermomachine.HeatFlow(Loop.Temperature, capacity, FreezerTarget, dt), MatterAccount.Structure);
            }

            Pipes.Tick(dt);

            if (PumpOn && ReturnOn)
                VentFromLoop(dt);

            // The matter tick's reactions stage: hot waste burns in the line too.
            _reactions.Run(Pipes.Ledger, _recipes, dt);
            SecondsRun += dt;
        }

        internal float ChamberTemperature()
        {
            float energy = 0f;
            float capacity = 0f;
            ForEachChamberCell(coord =>
            {
                Turf.TryGetCellHeat(coord, out float temperature, out float cellCapacity, out _);
                energy += temperature * cellCapacity;
                capacity += cellCapacity;
            });
            return capacity > 0f ? energy / capacity : 0f;
        }

        internal float ChamberMoles(GasId gas)
        {
            float total = 0f;
            ForEachChamberCell(coord => total += Turf.GetMoles(coord, gas));
            return total;
        }

        internal string Describe() =>
            $"t={SecondsRun:F0}s P={Model.InternalEnergy:F0} MeV integrity={Model.IntegrityPercent:F1}% "
            + $"chamber {ChamberTemperature():F0} K (limit {Model.TemperatureLimit:F0}) "
            + $"N2 {ChamberMoles(AtmosConstants.Nitrogen):F0} O2 {ChamberMoles(AtmosConstants.Oxygen):F1} "
            + $"plasma {ChamberMoles(AtmosConstants.Plasma):F1} CO2 {ChamberMoles(AtmosConstants.CarbonDioxide):F1}, "
            + $"loop {Loop.Temperature:F0} K {Loop.GetTotalMoles(_gasCount):F0} mol, waste filtered {WasteFiltered:F0} mol";

        public void Dispose() => Turf.Dispose();

        private void PumpIntoLoop(float dt)
        {
            float share = PumpShareOfCellPerSecond * dt;
            for (int id = 0; id < _gasCount; id++)
            {
                float moles = Turf.GetMoles(Intake, new GasId((ushort)id)) * share;
                if (moles > 0f)
                    Pipes.TryTransferMoles(LoopId, new GasId((ushort)id), moles, Intake, PipeTransferDirection.ToNetwork, out _);
            }
        }

        private void FilterLoop()
        {
            MatterSite line = PipeReservoirs.Network(LoopId);
            foreach (GasId gas in new[] { AtmosConstants.Plasma, AtmosConstants.Oxygen })
                WasteFiltered += Pipes.Ledger.TransferNow(line, MatterSite.External(MatterAccount.Admin), _cells.ReagentOf(gas.Value), Loop.Moles[gas.Value]);
        }

        private void VentFromLoop(float dt)
        {
            float total = Loop.GetTotalMoles(_gasCount);
            float excess = total - LoopCharge;
            if (excess <= 0f || total <= 0f)
                return;

            for (int id = 0; id < _gasCount; id++)
                _scratch[id] = Loop.Moles[id] * excess / total;

            for (int id = 0; id < _gasCount; id++)
            {
                if (_scratch[id] > 0f)
                    Pipes.TryTransferMoles(LoopId, new GasId((ushort)id), _scratch[id], Outlet, PipeTransferDirection.ToTurf, out _);
            }
        }

        private void ForEachChamberCell(Action<TileCoord> visit)
        {
            for (int x = 1; x <= ChamberSize; x++)
            {
                for (int z = 1; z <= ChamberSize; z++)
                    visit(new TileCoord(Crystal.MapId, x, z));
            }
        }

        private float[] Moles(float nitrogen)
        {
            float[] moles = new float[_gasCount];
            moles[AtmosConstants.Nitrogen.Value] = nitrogen;
            return moles;
        }

        private static float[] BuildSpecificHeats()
        {
            float[] heats = new float[AtmosConstants.DefaultGasCount];
            foreach (GasDefault gas in GasDefaults.Core)
                heats[gas.Id] = gas.SpecificHeat;

            return heats;
        }

        private static PlacedTileObject CreateHeatExchangePipe(List<GameObject> instantiated, TileMap map, Vector2Int origin)
        {
            var go = new GameObject($"HePipe_{origin}");
            instantiated.Add(go);

            PlacedTileObject placed = go.AddComponent<PlacedTileObject>();
            go.AddComponent<PipeAdjacencyConnector>();
            go.AddComponent<HeatExchangePipe>();

            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = TileObjectGenericType.Pipe;
            so.layer = TileLayer.PipeSurface;

            SetPrivateField(placed, "_tileObjectSo", so);
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            SetPrivateField(placed, "_worldOrigin", origin);
            SetPrivateField(placed, "_mapId", map.MapId);
            var position = new Vector3(origin.x, 0, origin.y);
            placed.transform.position = position;

            map.GetOrCreateTileLocation(TileLayer.PipeSurface, position).AddPlacedObject(placed, Direction.North);
            placed.transform.SetParent(map.transform);
            return placed;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(field, $"Field {fieldName} not found on {target.GetType().Name}");
            field.SetValue(target, value);
        }
    }
}
