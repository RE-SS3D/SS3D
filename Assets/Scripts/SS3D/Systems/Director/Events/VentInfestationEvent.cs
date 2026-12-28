using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;
using SS3D.Systems.Vision;
using UnityEngine;
using Random = System.Random;

namespace SS3D.Systems.Director.Events
{
    /// <summary>Rats climb out of a vent nobody can see (event-director.md §5).</summary>
    public class VentInfestationEvent : CreatureEvent
    {
        private const float EyeHeight = 1.5f;

        /// <summary>Metres from the vent's middle.</summary>
        private const float Spread = 0.35f;

        public override string Id => "vent-infestation";

        public override string Family => "vent-infestation";

        public override string DisplayName => "Vent infestation";

        public override IReadOnlyList<string> Jobs { get; } = new[] { Janitor };

        public override StationSystem Occupies => StationSystem.Vents;

        protected override string Creature => "rat";

        protected virtual int Fewest => 3;

        protected override int Most(int livingCrew) => 5;

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            // Where rats live first; anywhere else will do.
            List<TileCoord> vents = new();
            List<TileCoord> others = new();
            if (SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                foreach (IAtmosPortDevice port in atmos.PortRegistry.Ports)
                {
                    if (port is VentController vent && vent != null && StationRooms.TryRoom(vent.OriginTile, out AreaRecord room))
                    {
                        (room.ParentTag is "Service" or "Maintenance" ? vents : others).Add(vent.OriginTile);
                    }
                }
            }

            StationRooms.Shuffle(vents, random);
            StationRooms.Shuffle(others, random);
            vents.AddRange(others);
            List<Vector3> people = StationRooms.People();
            foreach (TileCoord vent in vents)
            {
                if (!IsSeen(vent, people))
                {
                    int count = random.Next(Fewest, Most(reading.LivingCrew) + 1);
                    plan = new CreaturePlan(vent, StationRooms.NameAt(vent), $"{count} × {Creature} out of a vent", count);
                    whyNot = null;
                    return true;
                }
            }

            return Refuse(vents.Count == 0 ? "no vent in a room" : "someone can see every vent", out plan, out whyNot);
        }

        public override string Start(EventPlan plan)
        {
            if (IsSeen(plan.Tile, StationRooms.People()))
            {
                return "someone can see the vent now";
            }

            CreaturePlan rats = (CreaturePlan)plan;
            for (int i = 0; i < rats.Count; i++)
            {
                Vector2 off = UnityEngine.Random.insideUnitCircle * Spread;
                LetIn(rats, plan.Tile.Centre + new Vector3(off.x, 0f, off.y), Quaternion.Euler(0f, UnityEngine.Random.value * 360f, 0f));
            }

            return rats.Creatures.Count > 0 ? null : "there are too many creatures already";
        }

        private static bool IsSeen(TileCoord vent, List<Vector3> people)
        {
            Vector3 at = vent.Centre + (Vector3.up * 0.5f);
            foreach (Vector3 person in people)
            {
                if (VisionLineOfSight.HasSight(person + (Vector3.up * EyeHeight), at))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The same with rats that bite.</summary>
    public sealed class HostileVentInfestationEvent : VentInfestationEvent
    {
        public override string Id => "vent-infestation-hostile";

        public override string DisplayName => "Vent infestation (hostile)";

        public override StationEventSize Size => StationEventSize.Medium;

        public override IReadOnlyList<string> Jobs { get; } = new[] { Security, Doctor };

        protected override string Creature => "hostilerat";

        protected override int Fewest => 2;

        protected override int Most(int livingCrew) => 3;
    }
}
