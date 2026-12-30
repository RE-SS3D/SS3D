using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;
using SS3D.Utils;

namespace SS3D.Systems.Director.Events
{
    /// <summary>Tears open one pipe in a room people use, away from the engine.</summary>
    public abstract class PipeEvent : StationEvent
    {
        public override StationSystem Occupies => StationSystem.Pipes;

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            List<GasPipeSegmentKey> pipes = new();
            PipeFaults faults = SubSystems.TryGet(out AtmosSubSystem atmos) ? atmos.PipeFaultSync?.Faults : null;
            faults?.CollectIntact(InARoom, pipes);

            pipes.Shuffle(random);
            foreach (GasPipeSegmentKey pipe in pipes)
            {
                if (Suits(faults, pipe) && !StationRooms.IsCritical(pipe.Coord))
                {
                    plan = Plan(pipe, StationRooms.NameAt(pipe.Coord), random);
                    whyNot = null;
                    return true;
                }
            }

            return Refuse("no pipe in a room that can tear", out plan, out whyNot);
        }

        public override string Start(EventPlan plan) =>
            SubSystems.TryGet(out AtmosSubSystem atmos) && atmos.PipeFaultSync != null && Tear(atmos.PipeFaultSync.Faults, (PipePlan)plan)
                ? null : "the pipe is gone or torn already";

        // Welded shut, or taken away.
        public override bool IsOver(EventPlan plan) =>
            !SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.PipeFaultSync?.Faults.IsRuptured(((PipePlan)plan).Pipe) != true;

        /// <summary>Whether tearing this pipe would do what the event is for.</summary>
        protected virtual bool Suits(PipeFaults faults, GasPipeSegmentKey pipe) => true;

        protected abstract PipePlan Plan(GasPipeSegmentKey pipe, string where, Random random);

        protected abstract bool Tear(PipeFaults faults, PipePlan plan);

        private static bool InARoom(TileCoord tile) => StationRooms.TryRoom(tile, out AreaRecord room) && !StationRooms.IsMaintenance(room);

        protected sealed class PipePlan : EventPlan
        {
            public PipePlan(GasPipeSegmentKey pipe, string where, string what, GasId gas = default)
                : base(pipe.Coord, where, what)
            {
                Pipe = pipe;
                Gas = gas;
            }

            public GasPipeSegmentKey Pipe { get; }

            /// <summary>What a leak pours out.</summary>
            public GasId Gas { get; }
        }
    }

    /// <summary>
    /// A pipe tears open, and its line and the room trade air until it is welded (event-director.md §5). On Firststation the waste
    /// line is near vacuum, so a tear draws a 30-tile room down 16 kPa in 90 s; the supply line is near the room's own pressure,
    /// where a tear does nothing anyone would notice (measured 2026-12-28).
    /// </summary>
    public sealed class BurstPipeEvent : PipeEvent
    {
        /// <summary>kPa between the line and the room.</summary>
        private const float LeastDifference = 50f;

        public override string Id => "burst-pipe";

        public override string DisplayName => "Burst pipe";

        public override IReadOnlyList<string> Jobs { get; } = new[] { Engineer };

        protected override bool Suits(PipeFaults faults, GasPipeSegmentKey pipe) => Math.Abs(faults.PressureInside(pipe)) >= LeastDifference;

        protected override PipePlan Plan(GasPipeSegmentKey pipe, string where, Random random) =>
            new(pipe, where, $"tears open a pipe ({pipe.Layer})");

        protected override bool Tear(PipeFaults faults, PipePlan plan) => faults.Rupture(plan.Pipe);
    }

    /// <summary>A pipe pours plasma or CO₂ into a room (event-director.md §5).</summary>
    public sealed class GasLeakEvent : PipeEvent
    {
        /// <summary>What leaks, as a share of the air the room holds: enough to burn or choke in one room, not on a station.</summary>
        private const float ShareOfRoom = 0.1f;

        /// <summary>A larger room leaks no more than one of this many tiles.</summary>
        private const int LargestRoom = 60;

        private const float LeakSeconds = 120f;

        public override string Id => "gas-leak";

        public override string DisplayName => "Gas leak";

        public override StationEventSize Size => StationEventSize.Medium;

        public override IReadOnlyList<string> Jobs { get; } = new[] { Engineer, Doctor };

        public override int MaxPerRound => 2;

        public override float MinGap => 900f;

        protected override PipePlan Plan(GasPipeSegmentKey pipe, string where, Random random)
        {
            bool plasma = random.Next(2) == 0;
            return new PipePlan(pipe, where, $"leaks {(plasma ? "plasma" : "CO₂")} from a pipe ({pipe.Layer})",
                plasma ? AtmosConstants.Plasma : AtmosConstants.CarbonDioxide);
        }

        protected override bool Tear(PipeFaults faults, PipePlan plan)
        {
            float perTile = AtmosPipeThermo.GetMolesForPressure(
                AtmosConstants.StandardPressure * ShareOfRoom, AtmosConstants.StandardTemperature, AtmosConstants.CellVolume);
            return faults.RuptureWithCharge(plan.Pipe, plan.Gas, perTile * StationRooms.CountTiles(plan.Tile, LargestRoom), LeakSeconds);
        }
    }
}
