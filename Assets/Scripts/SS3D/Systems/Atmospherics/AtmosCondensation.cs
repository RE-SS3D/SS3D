using SS3D.Core;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Water vapour leaving the air (2026-12_matter-model.md Decisions 68 and 70), a turf device every atmos tick. Below 303 K
    /// a cell gives the walls up to 0.25 mol a tick (/tg/'s <c>water_vapor</c> reaction, a wet floor it doesn't draw). A cell
    /// holding more than it saturates at by over 1.11 mol drops the whole excess on its floor as water at its temperature;
    /// where liquid can't lie, nothing condenses. Water alone condenses in this phase.
    /// </summary>
    public sealed class AtmosCondensation : IAtmosTurfDevice
    {
        private static readonly ProfilerMarker Marker = new("SS3D.Matter.Condense");

        // Water's, for a station whose registry isn't up (EditMode atmos).
        private const float WaterBoils = 373.15f;
        private const float WaterLatent = 40650f;

        /// <summary>The floor to condense onto; null takes the substances system's.</summary>
        public ICellFloor Floor { get; set; }

        public void ServerTick(AtmosLedgerSite cells, float deltaTime)
        {
            AtmosSimulation simulation = cells?.Simulation;
            MatterLedger ledger = cells?.Ledger;
            int vapour = AtmosConstants.WaterVapour.Value;
            ushort water = cells != null ? cells.ReagentOf(vapour) : ReagentRegistry.None;
            if (simulation == null || ledger == null || water == ReagentRegistry.None || simulation.CellCount == 0)
            {
                return;
            }

            using ProfilerMarker.AutoScope scope = Marker.Auto();
            ReagentDefinition definition = SubstancesSubSystem.CurrentRegistry?.Get(water);
            var found = new NativeList<Condensing>(Allocator.TempJob);
            try
            {
                new AtmosCondenseJob
                {
                    Moles = simulation.MolesRead,
                    Meta = simulation.CellMeta,
                    CellCount = simulation.CellCount,
                    Vapour = vapour,
                    Boils = definition != null ? definition.BoilingPointKelvin : WaterBoils,
                    Latent = definition != null ? definition.LatentHeatOfVaporisation : WaterLatent,
                    Litres = AtmosConstants.CellVolume * 1000f,
                    Sink = MatterPhase.SinkMolesPerSecond * deltaTime,
                    Found = found,
                }.Run();
                Apply(cells, ledger, water, found);
            }
            finally
            {
                found.Dispose();
            }
        }

        private void Apply(AtmosLedgerSite cells, MatterLedger ledger, ushort water, NativeList<Condensing> found)
        {
            ICellFloor floor = Floor ?? (SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.CellFloor : null);
            foreach (Condensing cell in found)
            {
                var air = MatterSite.Cell(cell.Cell);
                if (cell.Sink > 0f)
                {
                    ledger.TransferNow(air, MatterSite.External(MatterAccount.Structure), water, cell.Sink);
                }

                if (cell.Condense > 0f && floor != null && cells.TryGetCoord(cell.Cell, out TileCoord coord)
                    && floor.TryGetSite(new Vector3(coord.Grid.x, 0.5f, coord.Grid.y), out MatterSite onto))
                {
                    ledger.TransferNow(air, onto, water, cell.Condense, cell.Kelvin);
                }
            }
        }

        internal struct Condensing
        {
            public int Cell;
            public float Sink;
            public float Condense;
            public float Kelvin;
        }

        /// <summary>Over every cell, <c>exp</c> only where there is vapour: what each gives the walls and drops on its floor.</summary>
        [BurstCompile]
        internal struct AtmosCondenseJob : IJob
        {
            [ReadOnly] public NativeArray<float>.ReadOnly Moles;
            [ReadOnly] public NativeArray<AtmosCellMeta>.ReadOnly Meta;
            public int CellCount;
            public int Vapour;
            public float Boils;
            public float Latent;
            public float Litres;
            public float Sink;
            public NativeList<Condensing> Found;

            public void Execute()
            {
                for (int cell = 0; cell < CellCount; cell++)
                {
                    float held = Moles[cell * AtmosConstants.MaxGasTypes + Vapour];
                    AtmosCellMeta meta = Meta[cell];
                    if (held <= 0f || meta.State is AtmosCellState.Blocked)
                    {
                        continue;
                    }

                    float kelvin = meta.Temperature;
                    float sink = kelvin < MatterPhase.SinkBelowKelvin ? Mathf.Min(held, Sink) : 0f;
                    float excess = held - sink - MatterPhase.SaturationMoles(kelvin, Boils, Latent, Litres);
                    float condense = excess > MatterPhase.LeastCondensateMoles ? excess : 0f;
                    if (sink > 0f || condense > 0f)
                    {
                        Found.Add(new Condensing { Cell = cell, Sink = sink, Condense = condense, Kelvin = kelvin });
                    }
                }
            }
        }
    }
}
