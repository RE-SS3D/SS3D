using System;
using System.Collections.Generic;
using SS3D.Systems.Rounds;
using UnityEngine;
using Random = System.Random;

namespace SS3D.Systems.Director.Events
{
    /// <summary>A school of space carp comes in from outside, for a window with people near it (event-director.md §5).</summary>
    public class CarpMigrationEvent : CreatureEvent
    {
        /// <summary>One carp for this many living crew, within the event's own limits.</summary>
        private const int CrewPerCarp = 3;

        public override string Id => "carp-migration";

        public override string Family => "carp-migration";

        public override string DisplayName => "Carp migration";

        public override StationEventSize Size => StationEventSize.Medium;

        public override IReadOnlyList<string> Jobs { get; } = new[] { Security, Doctor, Engineer, Janitor };

        public override int MaxPerRound => 2;

        public override float MinGap => 900f;

        public override string Announcement => "A school of space carp is heading for the station. Stay away from the windows.";

        public override StationSystem Occupies => StationSystem.Space;

        protected override string Creature => "carp";

        protected virtual int Fewest => 2;

        protected virtual int Limit => 4;

        protected override int Most(int livingCrew) => Mathf.Clamp(Mathf.CeilToInt(livingCrew / (float)CrewPerCarp), Fewest, Limit);

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            List<Vector3> people = StationRooms.People();
            HullSpot? nearest = null;
            float shortest = float.PositiveInfinity;
            List<HullSpot> windows = StationHull.Read()?.Windows() ?? new List<HullSpot>();
            StationRooms.Shuffle(windows, random);
            foreach (HullSpot window in windows)
            {
                foreach (Vector3 person in people)
                {
                    Vector3 apart = person - window.Behind.Centre;
                    apart.y = 0f;
                    if (apart.sqrMagnitude < shortest)
                    {
                        shortest = apart.sqrMagnitude;
                        nearest = window;
                    }
                }
            }

            if (nearest is not { } target)
            {
                return Refuse(windows.Count == 0 ? "no window looks out on space" : "nobody is alive", out plan, out whyNot);
            }

            plan = new EventPlan(target.Hull, StationRooms.NameAt(target.Behind),
                $"{Most(reading.LivingCrew)} × {Creature} to a window {Mathf.Sqrt(shortest):0} m from someone");
            whyNot = null;
            return true;
        }
    }

    /// <summary>The same with a larger school.</summary>
    public sealed class LargeCarpMigrationEvent : CarpMigrationEvent
    {
        public override string Id => "carp-migration-large";

        public override string DisplayName => "Carp migration (large)";

        public override StationEventSize Size => StationEventSize.Large;

        protected override int Fewest => 5;

        protected override int Limit => 8;
    }
}
