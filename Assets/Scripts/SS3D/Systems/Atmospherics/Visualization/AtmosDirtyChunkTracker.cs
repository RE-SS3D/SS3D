using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Tracks which atmos chunks changed enough visually (pressure, temperature, composition, wind,
    /// fire, or state) to be worth re-sending to clients. Reused per tick so only chunks with a
    /// meaningful delta get a network patch, instead of broadcasting the whole map. Server-only.
    /// Scans <see cref="AtmosSimulation.ActiveCells"/> only — stagnant Inactive/Vacuum/Blocked
    /// tiles do not wake the dirty set. A cell compares against the values it last reported, not
    /// last tick's: a big room's slow drain changes each tick by less than any threshold, and
    /// clients would never hear of it. Chunks queue oldest first, so a cap on chunks per tick
    /// delays changes evenly instead of starving a chunk.
    /// </summary>
    public sealed class AtmosDirtyChunkTracker : IDisposable
    {
        private const float PressureEpsilonKpa = 0.5f;
        private const float TemperatureEpsilonKelvin = 0.5f;
        private const float FireEpsilon = 0.02f;
        private const float CompositionEpsilon = 0.02f;

        // Encoded wind, 0..1. Encoding follows the square root of speed, so a draught dying away counts.
        private const float FlowEpsilon = 0.04f;
        private const int CompositionChannels = AtmosCellVisualEncoding.CompositionGasChannels;

        // What each cell last reported.
        private NativeArray<float> _prevPressure;
        private NativeArray<float> _prevTemperature;
        private NativeArray<float> _prevFire;
        private NativeArray<Vector2> _prevFlow;
        private NativeArray<float> _prevComposition;
        private NativeArray<byte> _prevMask;
        private NativeList<int> _changedChunks;

        private readonly HashSet<Vector2Int> _dirtyChunks = new();
        private readonly Queue<Vector2Int> _dirtyOrder = new();

        public void Update(AtmosSimulation simulation)
        {
            if (simulation == null || simulation.CellCount == 0)
                return;

            EnsureCapacity(simulation.CellCount);

            IReadOnlyList<TileChunkRef> chunks = simulation.Chunks;
            _changedChunks.Clear();
            new ChangesJob
            {
                // Tick rebuilds the active list; EditMode tests may call Update without Tick, and every cell is read then.
                Cells = simulation.ActiveCells,
                ChunkCount = chunks.Count,
                Meta = simulation.CellMeta,
                Links = simulation.Neighbours,
                Flows = simulation.EdgeFlow,
                Moles = simulation.MolesRead,
                Burn = simulation.BurnIntensity,
                GasTypes = simulation.GasTypeCount,
                Pressure = _prevPressure,
                Temperature = _prevTemperature,
                Fire = _prevFire,
                Flow = _prevFlow,
                Composition = _prevComposition,
                Mask = _prevMask,
                ChangedChunks = _changedChunks,
            }.Run();

            for (int i = 0; i < _changedChunks.Length; i++)
                MarkDirty(chunks[_changedChunks[i]].ChunkKey);
        }

        /// <summary>
        /// Moves up to <paramref name="maxChunks"/> of the longest-waiting dirty chunks into
        /// <paramref name="results"/>. The rest stay queued for the next call.
        /// </summary>
        public void ConsumeDirtyChunks(List<Vector2Int> results, int maxChunks = int.MaxValue)
        {
            results.Clear();
            while (results.Count < maxChunks && _dirtyOrder.Count > 0)
            {
                Vector2Int chunk = _dirtyOrder.Dequeue();
                _dirtyChunks.Remove(chunk);
                results.Add(chunk);
            }
        }

        private void MarkDirty(Vector2Int chunk)
        {
            if (_dirtyChunks.Add(chunk))
                _dirtyOrder.Enqueue(chunk);
        }

        /// <summary>Forgets every cell and waiting chunk, and frees its arrays. As new after it: the next update makes them again.</summary>
        public void Dispose()
        {
            _dirtyChunks.Clear();
            _dirtyOrder.Clear();
            if (!_prevMask.IsCreated)
                return;

            _prevPressure.Dispose();
            _prevTemperature.Dispose();
            _prevFire.Dispose();
            _prevFlow.Dispose();
            _prevComposition.Dispose();
            _prevMask.Dispose();
            _changedChunks.Dispose();
        }

        private void EnsureCapacity(int cellCount)
        {
            if (_prevMask.IsCreated && _prevMask.Length >= cellCount)
                return;

            if (!_changedChunks.IsCreated)
                _changedChunks = new NativeList<int>(64, Allocator.Persistent);

            Grow(ref _prevPressure, cellCount);
            Grow(ref _prevTemperature, cellCount);
            Grow(ref _prevFire, cellCount);
            Grow(ref _prevFlow, cellCount);
            Grow(ref _prevMask, cellCount);
            Grow(ref _prevComposition, cellCount * CompositionChannels);
        }

        private static void Grow<T>(ref NativeArray<T> array, int length)
            where T : struct
        {
            var grown = new NativeArray<T>(length, Allocator.Persistent);
            if (array.IsCreated)
            {
                NativeArray<T>.Copy(array, grown, array.Length);
                array.Dispose();
            }

            array = grown;
        }

        // Compares each cell with what it last reported, and lists the chunks of those that moved, in the order it meets them.
        [BurstCompile]
        private struct ChangesJob : IJob
        {
            [ReadOnly] public NativeArray<int> Cells;
            public int ChunkCount;
            public NativeArray<AtmosCellMeta>.ReadOnly Meta;
            public NativeArray<AtmosNeighbours>.ReadOnly Links;
            public NativeArray<AtmosEdgeFlow>.ReadOnly Flows;
            public NativeArray<float>.ReadOnly Moles;
            public NativeArray<float>.ReadOnly Burn;
            public int GasTypes;
            public NativeArray<float> Pressure;
            public NativeArray<float> Temperature;
            public NativeArray<float> Fire;
            public NativeArray<Vector2> Flow;
            public NativeArray<float> Composition;
            public NativeArray<byte> Mask;
            public NativeList<int> ChangedChunks;

            public void Execute()
            {
                var listed = new NativeArray<bool>(ChunkCount, Allocator.Temp);
                bool all = Cells.Length == 0;
                int count = all ? ChunkCount * AtmosConstants.CellsPerChunk : Cells.Length;
                for (int i = 0; i < count; i++)
                {
                    int cell = all ? i : Cells[i];
                    int chunk = cell / AtmosConstants.CellsPerChunk;
                    if (!Report(cell) || chunk >= ChunkCount || listed[chunk])
                        continue;

                    listed[chunk] = true;
                    ChangedChunks.Add(chunk);
                }
            }

            private bool Report(int cell)
            {
                AtmosCellMeta meta = Meta[cell];
                byte mask = AtmosCellVisualEncoding.EncodeMask(meta.State, Links[cell]);
                bool changed = mask != Mask[cell];
                Mask[cell] = mask;

                // Blocked/vacuum/inactive cells don't drive visuals beyond their mask.
                if (!meta.IsSimulated)
                    return changed;

                float moles = 0f;
                for (int gas = 0; gas < GasTypes; gas++)
                    moles += Moles[(cell * AtmosConstants.MaxGasTypes) + gas];

                changed |= Moved(Pressure, cell, AtmosFluxConstants.PressureKpa(moles, meta.Temperature, meta.Volume), PressureEpsilonKpa);
                changed |= Moved(Temperature, cell, meta.Temperature, TemperatureEpsilonKelvin);
                changed |= Moved(Fire, cell, Burn[cell], FireEpsilon);

                Vector2 flow = AtmosCellVisualEncoding.EncodeFlow(AtmosWind.SampleCell(Meta, Flows, Links, Moles, GasTypes, cell));
                if ((flow - Flow[cell]).sqrMagnitude > FlowEpsilon * FlowEpsilon)
                {
                    Flow[cell] = flow;
                    changed = true;
                }

                return changed | CompositionMoved(cell);
            }

            private bool CompositionMoved(int cell)
            {
                int first = cell * AtmosConstants.MaxGasTypes;
                float total = 0f;
                for (int gas = 0; gas < CompositionChannels; gas++)
                    total += Moles[first + gas];

                bool changed = false;
                for (int gas = 0; gas < CompositionChannels; gas++)
                {
                    float share = total > 1e-6f ? Moles[first + gas] / total : Moles[first + gas];
                    changed |= Moved(Composition, (cell * CompositionChannels) + gas, share, CompositionEpsilon);
                }

                return changed;
            }

            private static bool Moved(NativeArray<float> reported, int index, float value, float epsilon)
            {
                if (Mathf.Abs(value - reported[index]) <= epsilon)
                    return false;

                reported[index] = value;
                return true;
            }
        }
    }
}
