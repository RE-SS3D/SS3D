using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Comms;
using SS3D.Systems.Electricity;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Director.Events
{
    /// <summary>
    /// The whole station loses power, and each room gets it back by itself after a while (event-director.md §5,
    /// /tg/ <c>grid_check.dm</c>). The main engine's rooms and the gravity generator's keep theirs.
    /// </summary>
    public sealed class GridCheckEvent : StationEvent
    {
        /// <summary>/tg/ <c>power_fail(60, 240)</c>, drawn for each room.</summary>
        public const float ShortestFailure = 60f;

        public const float LongestFailure = 240f;

        /// <summary>The rooms go dark one after another within this many seconds: all in one frame is a stutter.</summary>
        private const float Spread = 3f;

        // On a station with less power than this left, nobody would notice.
        private const int FewestRooms = 3;

        public override string Id => "grid-check";

        public override string DisplayName => "Grid check";

        public override StationEventSize Size => StationEventSize.Medium;

        public override IReadOnlyList<string> Jobs { get; } = new[] { Engineer };

        public override int MaxPerRound => 1;

        public override StationSystem Occupies => StationSystem.Power;

        protected override StationNews Announcement { get; } = new(
            "Abnormal activity detected in the station's power grid. As a precaution, the power is shut off for a few minutes.",
            CommsAudioTrackIds.PowerOff);

        public override StationNews EndAnnouncement { get; } = new(
            "Power has been restored to the station. We apologize for the inconvenience.", CommsAudioTrackIds.PowerOn);

        public override string WhyNot(in StationReading reading) => null;

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            List<IAreaApcOrigin> rooms = PoweredRooms();
            if (rooms.Count < FewestRooms)
            {
                return Refuse("too few rooms have power", out plan, out whyNot);
            }

            plan = new GridPlan(rooms[random.Next(rooms.Count)].OriginTile, rooms.Count, random.Next());
            whyNot = null;
            return true;
        }

        public override string Start(EventPlan plan)
        {
            GridPlan grid = (GridPlan)plan;
            List<IAreaApcOrigin> rooms = PoweredRooms();
            if (rooms.Count < FewestRooms)
            {
                return "too few rooms have power";
            }

            Random random = new(grid.Seed);
            foreach (IAreaApcOrigin room in rooms)
            {
                IApcMainBreaker breaker = (IApcMainBreaker)room;
                float seconds = ShortestFailure + ((float)random.NextDouble() * (LongestFailure - ShortestFailure));
                breaker.ServerFailPower(seconds, (float)random.NextDouble() * Spread);
                grid.Failed.Add(breaker);
            }

            return null;
        }

        public override bool IsOver(EventPlan plan) => ((GridPlan)plan).Failed.TrueForAll(breaker => IsGone(breaker) || !breaker.PowerFails);

        private static List<IAreaApcOrigin> PoweredRooms()
        {
            List<IAreaApcOrigin> rooms = new();
            if (SubSystems.TryGet(out AreaSubSystem areas))
            {
                foreach (AreaRecord room in areas.GetAllAreas())
                {
                    if (room.Apc is IApcMainBreaker { MainBreakerOn: true } && room.Apc.OriginTile.MapId == TileMapRegistry.StationId
                        && areas.IsAreaEquipmentPowered(room.Id) && !StationRooms.NeedsItsPower(room))
                    {
                        rooms.Add(room.Apc);
                    }
                }
            }

            return rooms;
        }

        private sealed class GridPlan : EventPlan
        {
            public GridPlan(TileCoord tile, int rooms, int seed)
                : base(tile, "the whole station", $"cuts the power of {rooms} rooms") => Seed = seed;

            public int Seed { get; }

            public List<IApcMainBreaker> Failed { get; } = new();
        }
    }
}
