using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Director.Events
{
    /// <summary>
    /// A storm outside upsets the electrics: one or two kinds of fault, never all of them (event-director.md §5). A larger cousin of
    /// /tg/ <c>electrical_storm.dm</c>, which only breaks lights.
    /// </summary>
    public sealed class ElectricalStormEvent : StationEvent
    {
        private const int MostKinds = 2;

        /// <summary>Between two faults, so that they aren't all heard at once.</summary>
        private const float FaultGap = 12f;

        // Each with the most times one storm does it, in rooms of their own.
        private static readonly (IStationFault Fault, int Most)[] Kinds =
        {
            (new BlownLightsFault(), 2),
            (new BreakerTripEvent(), 3),
            (new PumpSurgeFault(), 1),
            (new CellOverloadFault(), 1),
        };

        public override string Id => "electrical-storm";

        public override string DisplayName => "Electrical storm";

        public override StationEventSize Size => StationEventSize.Medium;

        public override IReadOnlyList<string> Jobs { get; } = new[] { Engineer, Janitor, Doctor };

        public override int MaxPerRound => 2;

        public override float MinGap => 900f;

        public override float Lead => 60f;

        public override StationSystem Occupies => StationSystem.Power;

        protected override StationNews Announcement { get; } = new(
            "An electrical storm is approaching the station. Expect power faults, and keep clear of equipment that whines, sparks or creaks.");

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            List<StormFault> faults = new();
            int kinds = random.Next(1, MostKinds + 1);
            foreach ((IStationFault fault, int most) in Kinds.OrderBy(_ => random.Next()))
            {
                if (kinds > 0 && AddFaults(fault, most, reading, random, faults))
                {
                    kinds--;
                }
            }

            if (faults.Count == 0)
            {
                return Refuse("nothing electrical to upset", out plan, out whyNot);
            }

            plan = new StormPlan(faults);
            whyNot = null;
            return true;
        }

        public override string Start(EventPlan plan)
        {
            Step(plan, 0f);
            return null;
        }

        public override void Step(EventPlan plan, float seconds)
        {
            List<StormFault> faults = ((StormPlan)plan).Faults;
            for (int i = 0; i < faults.Count; i++)
            {
                StormFault fault = faults[i];
                float since = seconds - (i * FaultGap);
                if (since < 0f || fault.IsDone)
                {
                    continue;
                }

                if (!fault.HasStarted)
                {
                    // What it would have hit may have gone in the meantime.
                    fault.HasStarted = true;
                    fault.IsDone = fault.Fault.Start(fault.Plan) != null;
                    continue;
                }

                fault.Fault.Step(fault.Plan, since);
                fault.IsDone = fault.Fault.IsOver(fault.Plan);
            }
        }

        public override bool IsOver(EventPlan plan) => ((StormPlan)plan).Faults.TrueForAll(fault => fault.IsDone);

        private static bool AddFaults(IStationFault fault, int most, in StationReading reading, Random random, List<StormFault> faults)
        {
            HashSet<string> rooms = new();
            for (int i = 0; i < most; i++)
            {
                if (fault.TryPlan(reading, random, out EventPlan plan, out _) && rooms.Add(plan.Where))
                {
                    faults.Add(new StormFault(fault, plan));
                }
            }

            return rooms.Count > 0;
        }

        private sealed class StormFault
        {
            public StormFault(IStationFault fault, EventPlan plan)
            {
                Fault = fault;
                Plan = plan;
            }

            public IStationFault Fault { get; }

            public EventPlan Plan { get; }

            public bool HasStarted { get; set; }

            /// <summary>Dealt with, or it never started.</summary>
            public bool IsDone { get; set; }
        }

        private sealed class StormPlan : EventPlan
        {
            public StormPlan(List<StormFault> faults)
                : base(faults[0].Plan.Tile, "the whole station", string.Join("; ", faults.Select(fault => fault.Plan.ToString()))) => Faults = faults;

            public List<StormFault> Faults { get; }
        }
    }
}
