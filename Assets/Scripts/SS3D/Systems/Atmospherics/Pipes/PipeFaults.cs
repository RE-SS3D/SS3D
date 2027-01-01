using System;
using System.Collections.Generic;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Server: the pipes that strain or have burst (atmospherics.md §8). A line over <see cref="PipeStress.RatingKpa"/>
    /// strains one of its pipes, picked at random; held there long enough that pipe ruptures, and from then on the line
    /// trades gas with the room through it until it is welded. Entries hold the pipe, not the line, because every pipe edit
    /// replaces the lines' records (<see cref="GasPipeNetworkRegistry.RebuildAround"/>). A station has a handful at most, so
    /// they are a list searched in order.
    /// </summary>
    public sealed class PipeFaults
    {
        public sealed class Entry
        {
            public GasPipeSegmentKey Key { get; internal set; }

            /// <summary>0 sound, 1 about to burst.</summary>
            public float Strain { get; internal set; }

            /// <summary>Its line is over the rating right now.</summary>
            public bool Over { get; internal set; }

            public bool Ruptured { get; internal set; }

            /// <summary>Moles a second pouring out into the room, 0 when room air goes in.</summary>
            public float FlowMolesPerSecond { get; internal set; }

            /// <summary>The gas its line holds most of, or <see cref="GasCanister.NoGas"/>.</summary>
            public byte Gas { get; internal set; } = GasCanister.NoGas;

            /// <summary>Seconds from sound to burst while a pump gone wild hammers it, whatever its line's pressure; 0 when none does.</summary>
            internal float HammerSeconds { get; set; }

            /// <summary>Whether what hammers it still runs.</summary>
            internal Func<bool> HammerRuns { get; set; }

            /// <summary>The pipe itself, so one laid in its place doesn't inherit the damage.</summary>
            internal PlacedTileObject Pipe { get; set; }

            internal GasPipeNetworkId LineId { get; set; }

            internal GasPipeNetworkRecord Line { get; set; }
        }

        private readonly AtmosPipeSimulation _pipes;
        private readonly TileMap _map;
        private readonly Func<float> _roll;
        private readonly List<Entry> _entries = new();
        private readonly List<Entry> _burst = new();
        private readonly List<(GasPipeSegmentKey Key, PlacedTileObject Pipe, float Weight)> _candidates = new();

        /// <param name="roll">A number from 0 to 1, for which pipe gives way.</param>
        public PipeFaults(AtmosPipeSimulation pipes, TileMap map, Func<float> roll = null)
        {
            _pipes = pipes;
            _map = map;
            _roll = roll ?? (() => UnityEngine.Random.value);
        }

        public IReadOnlyList<Entry> Entries => _entries;

        /// <summary>Pipes that burst, waiting for <see cref="PipeFaultSync"/> to announce them.</summary>
        public IReadOnlyList<Entry> PendingBursts => _burst;

        public void ClearPendingBursts() => _burst.Clear();

        public void Tick(float deltaTime)
        {
            ForgetRemovedPipes();
            StrainLines(deltaTime);

            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                if (entry.HammerSeconds > 0f && !entry.HammerRuns())
                    entry.HammerSeconds = 0f;

                if (entry.Ruptured)
                {
                    Vent(entry, deltaTime);
                }
                else if (entry.HammerSeconds > 0f)
                {
                    entry.Over = true;
                    entry.Strain = Mathf.Clamp01(entry.Strain + (deltaTime / entry.HammerSeconds));
                    if (entry.Strain >= 1f)
                        Rupture(entry.Key);
                }
                else if (!entry.Over)
                {
                    entry.Strain = PipeStress.StrainAfter(entry.Strain, 0f, deltaTime);
                    if (entry.Strain <= 0f)
                        _entries.RemoveAt(i);
                }
            }
        }

        /// <summary>Tears the pipe open, whatever its pressure. False when there is no such pipe, or it already is.</summary>
        public bool Rupture(GasPipeSegmentKey key)
        {
            Entry entry = Find(key);
            if (entry == null)
            {
                if (!AtmosPipeConnectivity.TryGetSegment(_map, key.Coord, key.Layer, out PlacedTileObject pipe))
                    return false;

                entry = Add(key, pipe);
            }

            if (entry.Ruptured)
                return false;

            entry.Strain = 1f;
            entry.Over = false;
            entry.HammerSeconds = 0f;
            entry.Ruptured = true;
            _burst.Add(entry);
            return true;
        }

        /// <summary>
        /// The pipe strains as if its line were over the rating, and bursts after <paramref name="seconds"/> unless
        /// <paramref name="isRunning"/> says no first; then it recovers like any other. It is asked every tick here, so stopping
        /// it saves the pipe whatever the one who started it is doing. False when there is no such pipe, or it has burst.
        /// </summary>
        public bool Hammer(GasPipeSegmentKey key, float seconds, Func<bool> isRunning)
        {
            Entry entry = Find(key);
            if (entry == null)
            {
                if (!CanRupture(key, out PlacedTileObject pipe))
                    return false;

                entry = Add(key, pipe);
            }

            if (entry.Ruptured)
                return false;

            entry.HammerSeconds = seconds;
            entry.HammerRuns = isRunning;
            return true;
        }

        public bool IsHammered(GasPipeSegmentKey key) => Find(key) is { HammerSeconds: > 0f } entry && entry.HammerRuns();

        /// <summary>The line's pipes that can burst within <paramref name="tiles"/> of <paramref name="from"/>, added to <paramref name="pipes"/>.</summary>
        public void CollectIntact(GasPipeNetworkId line, TileCoord from, int tiles, List<GasPipeSegmentKey> pipes)
        {
            if (!_pipes.Registry.TryGetNetwork(line, out GasPipeNetworkRecord record))
                return;

            foreach (GasPipeSegmentKey key in record.Segments)
            {
                Vector2Int apart = key.Coord.Grid - from.Grid;
                if (key.Coord.MapId == from.MapId && Mathf.Max(Mathf.Abs(apart.x), Mathf.Abs(apart.y)) <= tiles
                    && CanRupture(key, out _) && Find(key) is not { Ruptured: true })
                {
                    pipes.Add(key);
                }
            }
        }

        /// <summary>
        /// How far (kPa) the pipe's line is above the room over it, negative when below: what a tear there would blow out, or suck in.
        /// 0 for no such pipe.
        /// </summary>
        public float PressureInside(GasPipeSegmentKey key) =>
            _pipes.Registry.TryGetNetworkForSegment(key, out _, out GasPipeNetworkRecord line)
                ? line.GetPressure(_pipes.GasTypeCount) - _pipes.Cells.Simulation.GetCellPressure(key.Coord) : 0f;

        public bool IsRuptured(GasPipeSegmentKey key) => Find(key) is { Ruptured: true };

        /// <summary>Adds every sound pipe that can rupture, on the tiles <paramref name="on"/> accepts, to <paramref name="pipes"/>.</summary>
        public void CollectIntact(Func<TileCoord, bool> on, List<GasPipeSegmentKey> pipes)
        {
            foreach (GasPipeNetworkRecord line in _pipes.Registry.NetworkRecords)
            {
                foreach (GasPipeSegmentKey key in line.Segments)
                {
                    if (on(key.Coord) && CanRupture(key, out _) && Find(key) is not { Ruptured: true })
                        pipes.Add(key);
                }
            }
        }

        /// <summary>Every pipe on the station now.</summary>
        public HashSet<PlacedTileObject> AllPipes()
        {
            HashSet<PlacedTileObject> pipes = new();
            foreach (GasPipeNetworkRecord line in _pipes.Registry.NetworkRecords)
            {
                foreach (GasPipeSegmentKey key in line.Segments)
                {
                    if (PipeAt(key) is { } pipe)
                        pipes.Add(pipe);
                }
            }

            return pipes;
        }

        /// <summary>The pipe itself; null for none.</summary>
        public PlacedTileObject PipeAt(GasPipeSegmentKey key) =>
            AtmosPipeConnectivity.TryGetSegment(_map, key.Coord, key.Layer, out PlacedTileObject pipe) ? pipe : null;

        /// <summary>Closes a ruptured pipe; it is as good as new. False when it isn't ruptured.</summary>
        public bool Repair(TileCoord coord, TileLayer layer)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry entry = _entries[i];
                if (!entry.Ruptured || entry.Key.Layer != layer || entry.Key.Coord != coord)
                    continue;

                _entries.RemoveAt(i);
                return true;
            }

            return false;
        }

        private Entry Find(GasPipeSegmentKey key)
        {
            foreach (Entry entry in _entries)
            {
                if (entry.Key.Equals(key))
                    return entry;
            }

            return null;
        }

        private Entry Add(GasPipeSegmentKey key, PlacedTileObject pipe)
        {
            var entry = new Entry { Key = key, Pipe = pipe };
            if (_pipes.Registry.TryGetNetworkForSegment(key, out GasPipeNetworkId id, out GasPipeNetworkRecord line))
            {
                entry.LineId = id;
                entry.Line = line;
            }

            _entries.Add(entry);
            return entry;
        }

        // Also looks every pipe's line up again: an edit since the last tick may have replaced it.
        private void ForgetRemovedPipes()
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                entry.Over = false;
                if (!AtmosPipeConnectivity.TryGetSegment(_map, entry.Key.Coord, entry.Key.Layer, out PlacedTileObject pipe)
                    || pipe != entry.Pipe
                    || !_pipes.Registry.TryGetNetworkForSegment(entry.Key, out GasPipeNetworkId id, out GasPipeNetworkRecord line))
                {
                    _entries.RemoveAt(i);
                    continue;
                }

                entry.LineId = id;
                entry.Line = line;
            }
        }

        private void StrainLines(float deltaTime)
        {
            foreach (GasPipeNetworkRecord line in _pipes.Registry.NetworkRecords)
            {
                float pressure = line.GetPressure(_pipes.GasTypeCount);
                if (!PipeStress.IsOver(pressure))
                    continue;

                Entry weakest = WeakestOf(line);
                // An open line is already losing its pressure.
                if (weakest is { Ruptured: true })
                    continue;

                weakest ??= Pick(line);
                if (weakest == null)
                    continue;

                weakest.Over = true;
                weakest.Gas = DominantGas(line);
                weakest.Strain = PipeStress.StrainAfter(weakest.Strain, pressure, deltaTime);
                if (weakest.Strain >= 1f)
                    Rupture(weakest.Key);
            }
        }

        // The ruptured pipe if the line has one, else the one that strained the furthest (two lines may have been joined).
        private Entry WeakestOf(GasPipeNetworkRecord line)
        {
            Entry weakest = null;
            foreach (Entry entry in _entries)
            {
                if (!ReferenceEquals(entry.Line, line))
                    continue;

                if (entry.Ruptured)
                    return entry;

                if (weakest == null || entry.Strain > weakest.Strain)
                    weakest = entry;
            }

            return weakest;
        }

        /// <summary>The pipe of a line that gives way, or null when none of them can.</summary>
        private Entry Pick(GasPipeNetworkRecord line)
        {
            _candidates.Clear();
            float total = 0f;
            foreach (GasPipeSegmentKey key in line.Segments)
            {
                if (!CanRupture(key, out PlacedTileObject pipe))
                    continue;

                float weight = pipe.TryGetComponent(out HeatExchangePipe _) ? PipeStress.HeatExchangeWeight : 1f;
                _candidates.Add((key, pipe, weight));
                total += weight;
            }

            if (_candidates.Count == 0)
                return null;

            float at = _roll() * total;
            int picked = 0;
            while (picked < _candidates.Count - 1 && at >= _candidates[picked].Weight)
                at -= _candidates[picked++].Weight;

            return Add(_candidates[picked].Key, _candidates[picked].Pipe);
        }

        /// <summary>
        /// Only plain and heat-exchange pipes (<see cref="RupturablePipe"/>), where the gas has air to go into, and not under a
        /// wall or door: nobody could reach it there to weld it.
        /// </summary>
        private bool CanRupture(GasPipeSegmentKey key, out PlacedTileObject pipe)
        {
            if (!AtmosPipeConnectivity.TryGetSegment(_map, key.Coord, key.Layer, out pipe)
                || !pipe.TryGetComponent(out RupturablePipe _)
                || !_pipes.Cells.Simulation.TryGetCellHeat(key.Coord, out _, out _, out _))
            {
                return false;
            }

            var world = new Vector3(key.Coord.Grid.x, 0f, key.Coord.Grid.y);
            return !TileUnderfloorVisibility.IsUnderfloorLayer(key.Layer)
                || !AtmosPipeConnectivity.MapFor(_map, key.Coord).TryGetTileLocation(TileLayer.Turf, world, out ITileLocation location)
                || !location.TryGetPlacedObject(out PlacedTileObject turf)
                || turf == null
                || !TileUnderfloorVisibility.CoversUnderfloor(turf)
                || turf.GenericType == TileObjectGenericType.Floor;
        }

        private void Vent(Entry entry, float deltaTime)
        {
            entry.FlowMolesPerSecond = 0f;
            GasPipeNetworkRecord line = entry.Line;
            AtmosSimulation turf = _pipes.Cells.Simulation;
            TileCoord coord = entry.Key.Coord;
            if (line == null || !turf.TryGetCellHeat(coord, out float cellKelvin, out _, out _))
                return;

            float lineKpa = line.GetPressure(_pipes.GasTypeCount);
            float cellKpa = turf.GetCellPressure(coord);
            float volume = Mathf.Min(line.Volume, AtmosConstants.CellVolume);
            if (lineKpa > cellKpa)
            {
                float moles = PipeStress.FlowMoles(lineKpa, line.Temperature, cellKpa, volume, deltaTime);
                entry.Gas = DominantGas(line);
                entry.FlowMolesPerSecond = Move(entry, moles, line.GetTotalMoles(_pipes.GasTypeCount), outward: true) / deltaTime;
                return;
            }

            float cellMoles = 0f;
            for (int gas = 0; gas < _pipes.GasTypeCount; gas++)
                cellMoles += turf.GetMoles(coord, new GasId((ushort)gas));

            Move(entry, PipeStress.FlowMoles(cellKpa, cellKelvin, lineKpa, volume, deltaTime), cellMoles, outward: false);
        }

        // Each gas by its share of the side it leaves, through the ledger, which carries the heat with it.
        private float Move(Entry entry, float moles, float total, bool outward)
        {
            if (moles <= 0f || total <= 0f || _pipes.Ledger == null || !_pipes.Cells.TryGetSite(entry.Key.Coord, out MatterSite cell))
                return 0f;

            AtmosSimulation turf = _pipes.Cells.Simulation;
            MatterSite pipe = PipeReservoirs.Network(entry.LineId);
            float share = Mathf.Min(moles / total, 1f);
            float moved = 0f;
            for (int gas = 0; gas < _pipes.GasTypeCount; gas++)
            {
                ushort reagent = _pipes.Cells.ReagentOf(gas);
                float held = outward ? entry.Line.Moles[gas] : turf.GetMoles(entry.Key.Coord, new GasId((ushort)gas));
                if (held > 0f && reagent != ReagentRegistry.None)
                    moved += _pipes.Ledger.TransferNow(outward ? pipe : cell, outward ? cell : pipe, reagent, held * share);
            }

            if (moved > 0f)
                turf.ActivateRegion(entry.Key.Coord, 1);
            return moved;
        }

        private byte DominantGas(GasPipeNetworkRecord line)
        {
            byte dominant = GasCanister.NoGas;
            float most = 0f;
            for (int gas = 0; gas < _pipes.GasTypeCount; gas++)
            {
                if (line.Moles[gas] <= most)
                    continue;

                most = line.Moles[gas];
                dominant = (byte)gas;
            }

            return dominant;
        }
    }
}
