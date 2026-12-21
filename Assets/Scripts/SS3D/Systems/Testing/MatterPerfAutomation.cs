#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The matter model's server budget run (2026-12_matter-model.md, Decision 18; Testing/performance/README.md, Matter
    /// budget), on a host playing a round. <c>matter_sample</c> measures the atmos and floor liquid ticks and what the frames
    /// they fire in allocate over the frames they don't; <c>matter_room</c> lays the big room beside the station
    /// (<see cref="MatterPerfRoom"/>) and waits for its air; <c>matter_flood</c> floods the floor round the room's centre, or
    /// round the host with no room; <c>matter_breach</c> opens the room's far wall, or the hull wall nearest the host, to
    /// space. Writes JSON for Testing/performance/matter_perf.py after every sample.
    /// </summary>
    internal static class MatterPerfAutomation
    {
        // How far round the host a flood looks for floor; 5,000 tiles fit with room to spare on a station.
        private const int FloodReach = 60;

        private static readonly Report Result = new();
        private static readonly PerfErrors Errors = new();
        private static string OutputPath;

        public static bool Handles(string opcode) => opcode is "matter_output" or "matter_audit" or "matter_sample" or "matter_room" or "matter_flood" or "matter_breach";

        /// <summary>Runs one of the test script's matter budget opcodes, and signals it done.</summary>
        public static IEnumerator Run(object sender, AutomationInstruction instruction)
        {
            string[] args = instruction.Args;
            switch (instruction.Opcode)
            {
                // Where the samples write their JSON.
                case "matter_output":
                    OutputPath = instruction.ArgsJoined;
                    MatterPerfRoom.Floor.Clear();
                    Describe();
                    break;

                // on or off: the development-only census, which a release server doesn't run, in or out of the ticks' times.
                case "matter_audit":
                    MatterAudit.Enabled = args[0] == "on";
                    break;

                // <side>: a side × side floor walled in space beside the station, its air settled.
                case "matter_room":
                    int activeBefore = SubSystems.Get<AtmosSubSystem>().Simulation.ActiveCellCount;
                    Result.roomTiles = MatterPerfRoom.Build(int.Parse(args[0]));
                    yield return MatterPerfRoom.Settle(activeBefore, took => Result.roomSettleSeconds = took);
                    TestSignal.Emit(sender, "MatterRoomBuilt", Result.roomTiles.ToString(CultureInfo.InvariantCulture));
                    break;

                // <tiles> <litres a tile>: the nearest floor tiles round the room's centre, or the host's, flooded with water.
                case "matter_flood":
                    TestSignal.Emit(sender, "MatterFlooded", Flood(int.Parse(args[0]), Number(args[1])).ToString(CultureInfo.InvariantCulture));
                    break;

                // The room's far wall, or the hull wall nearest the host, opened to space, as destruction does.
                case "matter_breach":
                    TestSignal.Emit(sender, "MatterBreached", Breach());
                    break;

                // <label> <seconds>: the ticks and their allocations over that long.
                case "matter_sample":
                    yield return Sample(args[0], Number(args[1]));
                    TestSignal.Emit(sender, "MatterSampled", args[0]);
                    break;
            }
        }

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        private static void Describe()
        {
            Result.development = Debug.isDebugBuild;
            Result.unity = UnityEngine.Application.unityVersion;
            Result.cpu = $"{SystemInfo.processorType} ({SystemInfo.processorCount} threads)";
            UnityEngine.Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            UnityEngine.Application.targetFrameRate = -1;
        }

        private static Vector3 HostPosition()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own))
            {
                throw new InvalidOperationException("The matter budget run works round the host's own body: embark first.");
            }

            return own.transform.position;
        }

        private static int Flood(int count, float litres)
        {
            List<Vector3> floor = MatterPerfRoom.IsBuilt ? MatterPerfRoom.Floor : FloorRoundHost();
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            int poured = Mathf.Min(count, floor.Count);
            for (int i = 0; i < poured; i++)
            {
                liquids.Moves.Pour(floor[i], MatterSite.External(MatterAccount.Admin), CoreReagents.Water, litres);
            }

            Result.floodedTiles = poured;
            Debug.Log($"[matter-perf] flooded {poured} of {count} tiles asked for, {litres} L each");
            return poured;
        }

        // The host's surrounding floor, nearest first.
        private static List<Vector3> FloorRoundHost()
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            ITileQueryService query = tiles.QueryService;
            int map = tiles.CurrentMap.MapId;
            Vector3 centre = HostPosition();
            TileCoord home = query.WorldToTile(centre, map);
            var floor = new List<Vector3>();
            for (int x = -FloodReach; x <= FloodReach; x++)
            {
                for (int y = -FloodReach; y <= FloodReach; y++)
                {
                    TileCoord coord = new(map, home.Grid + new Vector2Int(x, y));
                    if (query.TryGetOccupancy(coord, out TileOccupancy occupancy) && occupancy.HasPlenum && !occupancy.HasWall && !occupancy.IsDoor)
                    {
                        Vector3 at = query.TileToWorld(coord);
                        at.y = centre.y;
                        floor.Add(at);
                    }
                }
            }

            floor.Sort((a, b) => (a - centre).sqrMagnitude.CompareTo((b - centre).sqrMagnitude));
            return floor;
        }

        private static string Breach()
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (MatterPerfRoom.IsBuilt)
            {
                if (!tiles.Construction.TryClearTile(MatterPerfRoom.FarWall, TileLayer.Turf, Direction.North).Success)
                {
                    throw new InvalidOperationException($"matter_breach: the room's far wall at {MatterPerfRoom.FarWall} could not be cleared");
                }

                Result.breachMetres = Vector3.Distance(MatterPerfRoom.FarWall, MatterPerfRoom.Centre);
                Debug.Log($"[matter-perf] breached the room's far wall at {MatterPerfRoom.FarWall}");
                return MatterPerfRoom.FarWall.ToString();
            }

            AtmosSimulation simulation = SubSystems.Get<AtmosSubSystem>().Simulation;
            Vector3 centre = HostPosition();
            Vector3 nearest = default;
            float best = float.MaxValue;
            simulation.ForEachCell((coord, index) =>
            {
                if (!AtmosAutomation.IsHullBetweenAirAndSpace(simulation, coord, index))
                {
                    return;
                }

                Vector3 world = tiles.QueryService.TileToWorld(coord);
                float distance = (world - centre).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = world;
                }
            });

            if (best == float.MaxValue || !tiles.Construction.TryClearTile(nearest, TileLayer.Turf, Direction.North).Success)
            {
                throw new InvalidOperationException("matter_breach: no hull wall between air and space could be cleared");
            }

            Result.breachMetres = Mathf.Sqrt(best);
            Debug.Log($"[matter-perf] breached the hull at {nearest}, {Result.breachMetres:F1} m from the host");
            return nearest.ToString();
        }

        /// <summary>
        /// Each frame: the ticks each channel fired and their milliseconds, and what the frame allocated. The allocation counter
        /// reads the frame before, so a frame's ticks are matched to it a frame later.
        /// </summary>
        private static IEnumerator Sample(string label, float seconds)
        {
            SimulationChannel atmos = AtmosSubSystem.Channel;
            SimulationChannel liquids = MatterTick.Liquids;
            SimulationChannel exchange = MatterTick.Exchange;
            SimulationChannel reactions = MatterTick.Reactions;
            using ProfilerRecorder allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            var atmosMs = new List<float>();
            var liquidMs = new List<float>();
            var exchangeMs = new List<float>();
            var reactionMs = new List<float>();
            var tickFrameBytes = new List<float>();
            var quietFrameBytes = new List<float>();
            long atmosTicks = atmos.TickCount;
            long liquidTicks = liquids.TickCount;
            long exchangeTicks = exchange.TickCount;
            long reactionTicks = reactions.TickCount;
            double atmosFire = atmos.FireMs;
            double liquidFire = liquids.FireMs;
            double exchangeFire = exchange.FireMs;
            double reactionFire = reactions.FireMs;
            bool? lastFrameTicked = null;
            int peakActiveCells = 0;
            int peakWetTiles = 0;
            AtmosSimulation simulation = SubSystems.Get<AtmosSubSystem>().Simulation;

            Errors.Begin();
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                if (lastFrameTicked.HasValue)
                {
                    (lastFrameTicked.Value ? tickFrameBytes : quietFrameBytes).Add(allocated.LastValue);
                }

                bool ticked = Record(atmos, ref atmosTicks, ref atmosFire, atmosMs) | Record(liquids, ref liquidTicks, ref liquidFire, liquidMs)
                    | Record(exchange, ref exchangeTicks, ref exchangeFire, exchangeMs)
                    | Record(reactions, ref reactionTicks, ref reactionFire, reactionMs);
                lastFrameTicked = ticked;
                peakActiveCells = Mathf.Max(peakActiveCells, simulation.ActiveCellCount);
                peakWetTiles = Mathf.Max(peakWetTiles, FloorLiquidView.WetTileCount);
            }

            Errors.End();
            var sample = new SamplePoint
            {
                label = label,
                seconds = seconds,
                atmos = Stats(atmosMs),
                liquids = Stats(liquidMs),
                exchange = Stats(exchangeMs),
                reactions = Stats(reactionMs),
                tickFrameBytes = Mean(tickFrameBytes),
                quietFrameBytes = Mean(quietFrameBytes),
                tickFrames = tickFrameBytes.Count,
                quietFrames = quietFrameBytes.Count,
                peakActiveCells = peakActiveCells,
                peakWetTiles = peakWetTiles,
                errors = Errors.Count,
                errorSamples = Errors.Samples,
            };
            Result.samples.Add(sample);
            Debug.Log($"[matter-perf] {label}: atmos p95 {sample.atmos.p95:F2} ms, liquids p95 {sample.liquids.p95:F2} ms, "
                + $"exchange p95 {sample.exchange.p95:F2} ms, reactions p95 {sample.reactions.p95:F2} ms, "
                + $"tick frames {sample.tickFrameBytes:F0} B over quiet {sample.quietFrameBytes:F0} B, errors {Errors.Count}");
            PerfWindows.Save(OutputPath, Result);
            yield return PerfWindows.Capture(OutputPath, $"matter_{label}.raw");
        }

        // A channel's ticks since the last frame, each its share of the milliseconds they took together.
        private static bool Record(SimulationChannel channel, ref long ticks, ref double fireMs, List<float> into)
        {
            long fired = channel.TickCount - ticks;
            if (fired <= 0)
            {
                return false;
            }

            float each = (float)((channel.FireMs - fireMs) / fired);
            for (long i = 0; i < fired; i++)
            {
                into.Add(each);
            }

            ticks = channel.TickCount;
            fireMs = channel.FireMs;
            return true;
        }

        private static float Mean(List<float> values)
        {
            float sum = 0f;
            foreach (float value in values)
            {
                sum += value;
            }

            return values.Count > 0 ? sum / values.Count : 0f;
        }

        private static TickStats Stats(List<float> values)
        {
            if (values.Count == 0)
            {
                return new TickStats();
            }

            values.Sort();
            return new TickStats
            {
                ticks = values.Count,
                mean = Mean(values),
                p50 = values[values.Count / 2],
                p95 = values[Mathf.Min(values.Count - 1, (int)(values.Count * 0.95f))],
                max = values[^1],
            };
        }

        [Serializable]
        private sealed class Report
        {
            public bool development;
            public string unity;
            public string cpu;
            public int roomTiles;
            public float roomSettleSeconds;
            public int floodedTiles;
            public float breachMetres;
            public List<SamplePoint> samples = new();
        }

        [Serializable]
        private sealed class SamplePoint
        {
            public string label;
            public float seconds;
            public TickStats atmos;
            public TickStats liquids;
            public TickStats exchange;
            public TickStats reactions;
            public float tickFrameBytes;
            public float quietFrameBytes;
            public int tickFrames;
            public int quietFrames;
            public int peakActiveCells;
            public int peakWetTiles;
            public int errors;
            public string[] errorSamples;
        }

        [Serializable]
        private sealed class TickStats
        {
            public int ticks;
            public float mean;
            public float p50;
            public float p95;
            public float max;
        }
    }
}
