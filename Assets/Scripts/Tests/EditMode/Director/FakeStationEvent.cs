using System;
using System.Collections.Generic;
using SS3D.Systems.Director;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;

namespace EditorTests.Director
{
    /// <summary>An event for the director's tests: every property as the test sets it, always with a target.</summary>
    public sealed class FakeStationEvent : IStationEvent
    {
        public FakeStationEvent(string id, StationEventSize size, params string[] jobs)
        {
            Id = id;
            Family = id;
            Size = size;
            Jobs = jobs;
        }

        public string Id { get; }

        public string Family { get; set; }

        public string DisplayName => Id;

        public StationEventSize Size { get; }

        public bool IsRequest { get; set; }

        public string MainJob => Jobs[0];

        public IReadOnlyList<string> Jobs { get; }

        public float Weight { get; set; } = 10f;

        public int MaxPerRound { get; set; } = 100;

        public float MinGap { get; set; }

        public int MinCrew { get; set; } = 1;

        public StationSystem Occupies { get; set; }

        public string Announcement => null;

        public bool CanAct { get; set; }

        /// <summary>What <see cref="WhyNot"/> says.</summary>
        public string Refusal { get; set; }

        /// <summary>Why there is no target; null for one.</summary>
        public string NoTarget { get; set; }

        public string WhyNot(in StationReading reading) => Refusal;

        public bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            whyNot = NoTarget;
            plan = NoTarget == null ? new EventPlan(default, "Test room", "does nothing") : null;
            return plan != null;
        }
    }
}
