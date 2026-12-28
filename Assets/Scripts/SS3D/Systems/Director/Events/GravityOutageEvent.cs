using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.Systems.Gravity;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Director.Events
{
    /// <summary>The gravity generator's breaker trips, and the station floats until it is reset (event-director.md §5).</summary>
    public sealed class GravityOutageEvent : StationEvent
    {
        public override string Id => "gravity-outage";

        public override string DisplayName => "Gravity outage";

        public override StationEventSize Size => StationEventSize.Medium;

        public override IReadOnlyList<string> Jobs { get; } = new[] { Engineer };

        public override int MaxPerRound => 1;

        public override StationSystem Occupies => StationSystem.Gravity;

        public override string Announcement => "The station's gravity generator has shut down. Engineering, please reset its breaker.";

        public override string AnnouncementSound => CommsAudioTrackIds.GravityAnomalies;

        public override string WhyNot(in StationReading reading) => Running() == null ? "no gravity generator is running" : null;

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            GravityGenerator generator = Running();
            if (generator == null)
            {
                return Refuse("no gravity generator is running", out plan, out whyNot);
            }

            TileCoord tile = TileMaps.TileOf(generator.transform);
            plan = new GeneratorPlan(generator, tile, StationRooms.NameAt(tile));
            whyNot = null;
            return true;
        }

        // It runs down for 100 seconds before anyone floats, so a quick Engineer saves the gravity (gravity.md §1).
        public override string Start(EventPlan plan)
        {
            GravityGenerator generator = ((GeneratorPlan)plan).Generator;
            if (generator == null || !generator.Breaker)
            {
                return "the gravity generator is already off";
            }

            generator.ServerSetBreaker(false);
            return null;
        }

        public override bool IsOver(EventPlan plan)
        {
            GravityGenerator generator = ((GeneratorPlan)plan).Generator;
            return generator == null || (generator.Breaker && generator.ProducesGravity);
        }

        private static GravityGenerator Running()
        {
            foreach (GravityGenerator generator in SceneRegistry<GravityGenerator>.All)
            {
                if (generator != null && generator.Breaker && generator.ProducesGravity && generator.Powered)
                {
                    return generator;
                }
            }

            return null;
        }

        private sealed class GeneratorPlan : EventPlan
        {
            public GeneratorPlan(GravityGenerator generator, TileCoord tile, string where)
                : base(tile, where, "trips the gravity generator's breaker") => Generator = generator;

            public GravityGenerator Generator { get; }
        }
    }
}
