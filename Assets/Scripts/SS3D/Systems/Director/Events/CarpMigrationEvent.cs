using System;
using System.Collections.Generic;
using SS3D.Systems.Comms;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;
using UnityEngine;
using Random = System.Random;

namespace SS3D.Systems.Director.Events
{
    /// <summary>A school of space carp comes in from outside, for a window with people near it (event-director.md §5).</summary>
    public class CarpMigrationEvent : CreatureEvent
    {
        /// <summary>One carp for this many living crew, within the event's own limits.</summary>
        private const int CrewPerCarp = 3;

        /// <summary>Tiles past the map's edge they come from. A path reaches 12 past it, and the last row starts 2 further out.</summary>
        private const int BeyondEdge = 8;

        /// <summary>A window far inside the map's edge gets them from this near instead: a path is at most 80 tiles long.</summary>
        private const int Furthest = 60;

        /// <summary>They swim side by side, this many to a row and this many tiles apart.</summary>
        private const int PerRow = 3;
        private const int Apart = 2;

        /// <summary>Seconds until one that got nowhere gives up on its window.</summary>
        private const float Patience = 120f;

        public override string Id => "carp-migration";

        public override string Family => "carp-migration";

        public override string DisplayName => "Carp migration";

        public override StationEventSize Size => StationEventSize.Medium;

        public override IReadOnlyList<string> Jobs { get; } = new[] { Security, Doctor, Engineer, Janitor };

        public override int MaxPerRound => 2;

        public override float MinGap => 900f;

        public override string Announcement => "A school of space carp is heading for the station. Stay away from the windows.";

        public override string AnnouncementSound => CommsAudioTrackIds.Lifesigns;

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
            StationHull hull = StationHull.Read();
            List<HullSpot> windows = hull?.Windows() ?? new List<HullSpot>();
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

            int count = Most(reading.LivingCrew);
            plan = new SchoolPlan(hull, target, count, $"{count} × {Creature} to a window {Mathf.Sqrt(shortest):0} m from someone");
            whyNot = null;
            return true;
        }

        public override string Start(EventPlan plan)
        {
            SchoolPlan school = (SchoolPlan)plan;
            foreach ((Vector3 from, Vector3 to) in school.Ways)
            {
                Vector3 way = to - from;
                way.y = 0f;
                LetIn(school, from, Quaternion.LookRotation(way))?.ServerMigrate(to, Patience);
            }

            return school.Creatures.Count > 0 ? null : "there are too many creatures already";
        }

        private sealed class SchoolPlan : CreaturePlan
        {
            public SchoolPlan(StationHull hull, HullSpot window, int count, string what)
                : base(window.Hull, StationRooms.NameAt(window.Behind), what, count)
            {
                Vector2Int side = new(window.Inward.y, window.Inward.x);
                int distance = Math.Min(window.Outside + BeyondEdge, Furthest);
                for (int i = 0; i < count; i++)
                {
                    // The middle one first, then one to each side of it.
                    int across = i % PerRow;
                    Vector2Int off = side * (across == 0 ? 0 : across == 1 ? Apart : -Apart);
                    Ways.Add((InSpace(hull, window.Hull.Offset(-window.Inward * (distance + (i / PerRow))), off),
                        InSpace(hull, window.Hull.Offset(-window.Inward), off)));
                }
            }

            /// <summary>Where each comes from, and where it heads: just outside the window.</summary>
            public List<(Vector3 From, Vector3 To)> Ways { get; } = new();

            // Beside the straight line in, which is open all the way; back on it where something is built.
            private static Vector3 InSpace(StationHull hull, TileCoord tile, Vector2Int off) =>
                (hull.IsSpace(tile.Offset(off)) ? tile.Offset(off) : tile).Centre;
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
