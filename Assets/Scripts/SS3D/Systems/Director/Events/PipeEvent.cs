using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Director.Events
{
    /// <summary>Tears open one pipe in a room people use, away from the engine.</summary>
    public abstract class PipeEvent : StationEvent
    {
        public override StationSystem Occupies => StationSystem.Pipes;

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            List<GasPipeSegmentKey> pipes = new();
            if (SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.PipeFaultSync?.Faults.CollectIntact(InARoom, pipes);
            }

            StationRooms.Shuffle(pipes, random);
            foreach (GasPipeSegmentKey pipe in pipes)
            {
                if (!StationRooms.IsCritical(pipe.Coord))
                {
                    plan = new EventPlan(pipe.Coord, StationRooms.NameAt(pipe.Coord), Describe(pipe, random));
                    whyNot = null;
                    return true;
                }
            }

            return Refuse("no pipe in a room that can tear", out plan, out whyNot);
        }

        protected abstract string Describe(GasPipeSegmentKey pipe, Random random);

        private static bool InARoom(TileCoord tile) => StationRooms.TryRoom(tile, out AreaRecord room) && !StationRooms.IsMaintenance(room);
    }

    /// <summary>A pipe tears open and its line loses pressure until it is welded (event-director.md §5).</summary>
    public sealed class BurstPipeEvent : PipeEvent
    {
        public override string Id => "burst-pipe";

        public override string DisplayName => "Burst pipe";

        public override IReadOnlyList<string> Jobs { get; } = new[] { Engineer };

        protected override string Describe(GasPipeSegmentKey pipe, Random random) => $"tears open a pipe ({pipe.Layer})";
    }

    /// <summary>A pipe pours plasma or CO₂ into a room (event-director.md §5).</summary>
    public sealed class GasLeakEvent : PipeEvent
    {
        public override string Id => "gas-leak";

        public override string DisplayName => "Gas leak";

        public override StationEventSize Size => StationEventSize.Medium;

        public override IReadOnlyList<string> Jobs { get; } = new[] { Engineer, Doctor };

        public override int MaxPerRound => 2;

        public override float MinGap => 900f;

        protected override string Describe(GasPipeSegmentKey pipe, Random random) =>
            $"leaks {(random.Next(2) == 0 ? "plasma" : "CO₂")} from a pipe ({pipe.Layer})";
    }
}
