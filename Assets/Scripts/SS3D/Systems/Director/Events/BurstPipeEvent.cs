using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile;
using SS3D.Utils;

namespace SS3D.Systems.Director.Events
{
    /// <summary>
    /// An old pipe of the station gives out, and its line and the room trade air until it is welded (event-director.md §5, Rare
    /// surprises). Never one a player laid. On Firststation the waste line is near vacuum, so a tear draws a 30-tile room down
    /// 16 kPa in 90 s; the supply line is near the room's own pressure, where a tear does nothing anyone would notice (measured
    /// 2026-12-28).
    /// </summary>
    public sealed class BurstPipeEvent : StationEvent
    {
        /// <summary>kPa between the line and the room.</summary>
        private const float LeastDifference = 50f;

        public override string Id => "burst-pipe";

        public override string DisplayName => "Old pipe bursts";

        public override IReadOnlyList<string> Jobs { get; } = new[] { Engineer };

        public override int MaxPerRound => 1;

        public override float RoundChance => RareChance;

        public override StationSystem Occupies => StationSystem.Pipes;

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            List<GasPipeSegmentKey> pipes = new();
            PipeFaults faults = SubSystems.TryGet(out AtmosSubSystem atmos) ? atmos.PipeFaultSync?.Faults : null;
            faults?.CollectIntact(tile => StationRooms.TryRoom(tile, out _), pipes);

            HashSet<PlacedTileObject> old = reading.OldPipes;
            pipes.Shuffle(random);
            foreach (GasPipeSegmentKey pipe in pipes)
            {
                if (Math.Abs(faults.PressureInside(pipe)) >= LeastDifference && !StationRooms.IsCritical(pipe.Coord)
                    && (old == null || old.Contains(faults.PipeAt(pipe))))
                {
                    plan = new PipePlan(pipe, StationRooms.NameAt(pipe.Coord), $"tears open a pipe ({pipe.Layer})");
                    whyNot = null;
                    return true;
                }
            }

            return Refuse("no old pipe that can tear", out plan, out whyNot);
        }

        public override string Start(EventPlan plan) =>
            SubSystems.TryGet(out AtmosSubSystem atmos) && atmos.PipeFaultSync?.Faults.Rupture(((PipePlan)plan).Pipe) == true
                ? null : "the pipe is gone or torn already";

        // Welded shut, or taken away.
        public override bool IsOver(EventPlan plan) =>
            !SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.PipeFaultSync?.Faults.IsRuptured(((PipePlan)plan).Pipe) != true;

        private sealed class PipePlan : EventPlan
        {
            public PipePlan(GasPipeSegmentKey pipe, string where, string what)
                : base(pipe.Coord, where, what) => Pipe = pipe;

            public GasPipeSegmentKey Pipe { get; }
        }
    }
}
