using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using Random = System.Random;

namespace SS3D.Systems.Director.Events
{
    /// <summary>
    /// A surge sets a pump going wild. It spits sparks and hammers a pipe near its outlet, which creaks and then bursts, unless
    /// someone switches the pump off (event-director.md §5). It can't overpressure the line for real: a pump stalls 450 kPa above
    /// its inlet, and there isn't that much gas.
    /// </summary>
    public sealed class PumpSurgeFault : IStationFault
    {
        public const float SecondsToBurst = 60f;

        /// <summary>Tiles from the pump: near enough that who hears the pipe sees the pump.</summary>
        private const int Reach = 6;

        private const float SparkSeconds = 4f;

        public bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            List<PumpPlan> plans = new();
            if (SubSystems.TryGet(out AtmosSubSystem atmos) && atmos.PipeFaultSync != null)
            {
                List<GasPipeSegmentKey> pipes = new();
                foreach (IAtmosPortDevice port in atmos.PortRegistry.Ports)
                {
                    if (port is not AtmosPumpController { Regulation: not PumpRegulation.None } pump || pump == null || pump.IsBroken || !pump.IsPowered()
                        || pump.OriginTile.MapId != TileMapRegistry.StationId || StationRooms.IsCritical(pump.OriginTile)
                        || !pump.TryGetConnectedNetwork(out GasPipeNetworkId line))
                    {
                        continue;
                    }

                    pipes.Clear();
                    atmos.PipeFaultSync.Faults.CollectIntact(line, pump.OriginTile, Reach, pipes);
                    pipes.RemoveAll(pipe => StationRooms.IsCritical(pipe.Coord));
                    if (pipes.Count > 0)
                    {
                        plans.Add(new PumpPlan(pump, pipes[random.Next(pipes.Count)]));
                    }
                }
            }

            plan = plans.Count > 0 ? plans[random.Next(plans.Count)] : null;
            whyNot = plan == null ? "no pump with pipes to burst" : null;
            return plan != null;
        }

        public string Start(EventPlan plan)
        {
            PumpPlan surge = (PumpPlan)plan;
            if (surge.Pump == null || surge.Pump.IsBroken || !surge.Pump.IsPowered()
                || Faults?.Hammer(surge.Pipe, SecondsToBurst, () => Runs(surge.Pump)) != true)
            {
                return "the pump or its pipe is gone";
            }

            surge.Pump.ServerSetEnabled(true);
            surge.IsWild = true;
            Spark(surge, 0f);
            return null;
        }

        public void Step(EventPlan plan, float seconds)
        {
            PumpPlan surge = (PumpPlan)plan;
            if (!surge.IsWild)
            {
                return;
            }

            // Stopped, or its pipe burst: it stays an ordinary pump after that.
            if (Faults?.IsHammered(surge.Pipe) != true)
            {
                surge.IsWild = false;
                return;
            }

            if (seconds >= surge.NextSpark)
            {
                Spark(surge, seconds);
            }
        }

        // Switched off in time, or welded.
        public bool IsOver(EventPlan plan) => !((PumpPlan)plan).IsWild && Faults?.IsRuptured(((PumpPlan)plan).Pipe) != true;

        private static PipeFaults Faults => SubSystems.TryGet(out AtmosSubSystem atmos) ? atmos.PipeFaultSync?.Faults : null;

        // Off, out of power, smashed or taken away: any of them stops it.
        private static bool Runs(AtmosPumpController pump) => pump != null && pump.IsEnabled && pump.IsPowered() && !pump.IsBroken;

        private static void Spark(PumpPlan surge, float seconds)
        {
            surge.NextSpark = seconds + SparkSeconds;
            HazardSubSystem.ServerSpark(surge.Pump.transform.position + (Vector3.up * 0.4f), surge.Pump);
        }

        private sealed class PumpPlan : EventPlan
        {
            public PumpPlan(AtmosPumpController pump, GasPipeSegmentKey pipe)
                : base(pump.OriginTile, StationRooms.NameAt(pump.OriginTile), $"sends a pump wild, which hammers the pipe on {pipe.Coord}")
            {
                Pump = pump;
                Pipe = pipe;
            }

            public AtmosPumpController Pump { get; }

            public GasPipeSegmentKey Pipe { get; }

            public bool IsWild { get; set; }

            public float NextSpark { get; set; }
        }
    }
}
