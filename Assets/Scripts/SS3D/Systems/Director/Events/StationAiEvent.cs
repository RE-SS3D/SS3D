using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.Systems.Furniture;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Director.Events
{
    /// <summary>
    /// Something that happens to the station AI, in the core it lives in (event-director.md §5). On a server without one,
    /// or on a map without a core, none of these comes.
    /// </summary>
    public abstract class StationAiEvent : StationEvent
    {
        /// <summary>The same for a silly law and a murderous one, so that only the AI's own behaviour tells which it was.</summary>
        protected static readonly StationNews IonStorm = new(
            "Ion storm detected near the station. Please check all AI-controlled equipment for errors.", CommsAudioTrackIds.IonStorm);

        public override StationSystem Occupies => StationSystem.Ai;

        public override IReadOnlyList<string> Jobs { get; } = new[] { Captain };

        public override int MaxPerRound => 1;

        protected abstract string What { get; }

        /// <summary>Laws that were changed already, by an admin or an earlier storm, are left alone.</summary>
        protected virtual bool NeedsStandardLaws => true;

        public override string WhyNot(in StationReading reading)
        {
            AiCore core = Inhabited();
            if (core == null)
            {
                return "no station AI is answering";
            }

            return NeedsStandardLaws && !core.Resident.HasStandardLaws ? "the station AI's laws were changed already" : null;
        }

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            whyNot = WhyNot(reading);
            if (whyNot != null)
            {
                return Refuse(whyNot, out plan, out whyNot);
            }

            AiCore core = Inhabited();
            TileCoord tile = TileMaps.TileOf(core.transform);
            plan = new CorePlan(core, random.Next(), tile, StationRooms.NameAt(tile), What);
            return true;
        }

        public override string Start(EventPlan plan)
        {
            CorePlan corePlan = (CorePlan)plan;
            IAiCoreResident ai = ResidentOf(plan);
            return ai is not { IsAnswering: true } ? "the station AI isn't answering any more" : Hit(ai, new Random(corePlan.Seed));
        }

        public override bool IsOver(EventPlan plan) => ResidentOf(plan) is not { } ai || IsOver(ai);

        /// <summary>Null, or why it couldn't.</summary>
        protected abstract string Hit(IAiCoreResident ai, Random random);

        protected virtual bool IsOver(IAiCoreResident ai) => ai.HasStandardLaws;

        private static IAiCoreResident ResidentOf(EventPlan plan)
        {
            AiCore core = ((CorePlan)plan).Core;
            return core == null ? null : core.Resident;
        }

        private static AiCore Inhabited()
        {
            foreach (AiCore core in SceneRegistry<AiCore>.All)
            {
                if (core != null && core.Resident is { IsAnswering: true })
                {
                    return core;
                }
            }

            return null;
        }

        private sealed class CorePlan : EventPlan
        {
            public CorePlan(AiCore core, int seed, TileCoord tile, string where, string what) : base(tile, where, what)
            {
                Core = core;
                Seed = seed;
            }

            public AiCore Core { get; }

            public int Seed { get; }
        }
    }
}
