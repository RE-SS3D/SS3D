using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.Systems.Rounds;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using Random = System.Random;

namespace SS3D.Systems.Director.Events
{
    /// <summary>
    /// Rocks fly at one side of the station, one after another, and open the walls and windows they hit (event-director.md §5,
    /// /tg/ <c>meteors/meteor_waves.dm</c>). Central Command names the side while there is time to leave its rooms.
    /// </summary>
    public class MeteorShowerEvent : StationEvent
    {
        /// <summary>The last rock comes this long after the first.</summary>
        private const float ShowerSeconds = 45f;

        public override string Id => "meteor-shower";

        public override string Family => "meteor-shower";

        public override string DisplayName => "Meteor shower";

        public override StationEventSize Size => StationEventSize.Medium;

        public override IReadOnlyList<string> Jobs { get; } = new[] { Engineer, Doctor };

        public override int MaxPerRound => 2;

        public override float MinGap => 900f;

        public override float Lead => 90f;

        public override StationSystem Occupies => StationSystem.Hull;

        protected virtual int Rocks => 4;

        /// <summary>Of the blast behind the hull: enough to hurt whoever stands there, and to throw them.</summary>
        protected virtual float Yield => 60f;

        protected virtual float Falloff => 30f;

        public override StationNews AnnouncementOf(EventPlan plan) => new(
            $"Meteors have been detected on a collision course with the {((MeteorPlan)plan).Side} side of the station. Please leave its outer rooms.",
            CommsAudioTrackIds.Meteors);

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            List<Vector2Int> ways = StationHull.Read()?.WaysIn(Rocks, Yield, Falloff);
            if (ways == null || ways.Count == 0)
            {
                return Refuse("no side with enough walls or windows that have space outside and a room behind", out plan, out whyNot);
            }

            plan = new MeteorPlan(ways[random.Next(ways.Count)], Rocks, random.Next());
            whyNot = null;
            return true;
        }

        public override string Start(EventPlan plan) => Launch((MeteorPlan)plan) ? null : "nothing is left there to hit";

        public override void Step(EventPlan plan, float seconds)
        {
            MeteorPlan shower = (MeteorPlan)plan;
            shower.IsFalling = seconds < ShowerSeconds + HazardSubSystem.FlightSeconds;
            float gap = ShowerSeconds / (Rocks - 1);
            while (shower.Launched < Rocks && seconds >= shower.Launched * gap)
            {
                Launch(shower);
            }
        }

        public override bool IsOver(EventPlan plan)
        {
            MeteorPlan shower = (MeteorPlan)plan;
            return !shower.IsFalling && shower.Hits.TrueForAll(StationHull.IsSealed);
        }

        // A line whose hull is gone meets a girder or bare deck, so no two rocks take the same hole.
        private bool Launch(MeteorPlan shower)
        {
            shower.Launched++;
            if (!SubSystems.TryGet(out HazardSubSystem hazards) || StationHull.Read() is not { } hull
                || !hull.TryFind(shower.Random, shower.Inward, Yield, Falloff, out HullSpot spot))
            {
                return false;
            }

            shower.Hits.Add(spot.Hull);
            hazards.ServerLaunchMeteor(spot.Hull, spot.Inward, spot.Outside, Yield, Falloff);
            return true;
        }

        private sealed class MeteorPlan : EventPlan
        {
            public MeteorPlan(Vector2Int inward, int rocks, int seed)
                : base(new TileCoord(TileMapRegistry.StationId, 0, 0), $"the {SideOf(inward)} side", $"throws {rocks} meteors")
            {
                Inward = inward;
                Side = SideOf(inward);
                Random = new Random(seed);
            }

            /// <summary>The way they fly.</summary>
            public Vector2Int Inward { get; }

            public string Side { get; }

            public Random Random { get; }

            public int Launched { get; set; }

            public bool IsFalling { get; set; } = true;

            public List<TileCoord> Hits { get; } = new();

            private static string SideOf(Vector2Int inward) => inward.y switch
            {
                > 0 => "south",
                < 0 => "north",
                _ => inward.x > 0 ? "west" : "east",
            };
        }
    }

    /// <summary>More and larger rocks, over the same time.</summary>
    public sealed class LargeMeteorShowerEvent : MeteorShowerEvent
    {
        public override string Id => "meteor-shower-large";

        public override string DisplayName => "Large meteor shower";

        public override StationEventSize Size => StationEventSize.Large;

        protected override int Rocks => 9;

        protected override float Yield => 95f;

        protected override float Falloff => 35f;
    }
}
