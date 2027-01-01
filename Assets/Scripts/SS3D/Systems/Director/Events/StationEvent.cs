using System;
using System.Collections.Generic;
using SS3D.Systems.Electricity;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.Director.Events
{
    /// <summary>What most events have in common; the rest say what differs.</summary>
    public abstract class StationEvent : IStationEvent
    {
        protected const string Engineer = "Engineer";
        protected const string Doctor = "Doctor";
        protected const string Janitor = "Janitor";
        protected const string Security = "Security";
        protected const string Captain = "Captain";

        /// <summary>The <see cref="RoundChance"/> of a surprise: about once in 20 rounds.</summary>
        protected const float RareChance = 0.05f;

        public abstract string Id { get; }

        public virtual string Family => Id;

        public abstract string DisplayName { get; }

        public virtual StationEventSize Size => StationEventSize.Small;

        public virtual bool IsRequest => false;

        public string MainJob => Jobs[0];

        /// <summary>The first is the <see cref="MainJob"/>.</summary>
        public abstract IReadOnlyList<string> Jobs { get; }

        public virtual float Weight => 10f;

        public virtual int MaxPerRound => 3;

        public virtual float MinGap => 480f;

        public virtual int MinCrew => 1;

        public virtual float RoundChance => 1f;

        public virtual float Lead => 0f;

        public abstract StationSystem Occupies { get; }

        /// <summary>The same whatever it hits; else override <see cref="AnnouncementOf"/>.</summary>
        protected virtual StationNews Announcement => null;

        public virtual StationNews EndAnnouncement => null;

        public virtual bool CanAct => true;

        public virtual string WhyNot(in StationReading reading) => null;

        public abstract bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot);

        public abstract string Start(EventPlan plan);

        public virtual StationNews AnnouncementOf(EventPlan plan) => Announcement;

        public virtual void Step(EventPlan plan, float seconds)
        {
        }

        public abstract bool IsOver(EventPlan plan);

        protected static bool Refuse(string why, out EventPlan plan, out string whyNot)
        {
            plan = null;
            whyNot = why;
            return false;
        }

        /// <summary>An APC taken off its wall: a destroyed Unity object behind an interface isn't null.</summary>
        protected static bool IsGone(IApcMainBreaker breaker) => breaker is not UnityEngine.Object apc || apc == null;
    }
}
