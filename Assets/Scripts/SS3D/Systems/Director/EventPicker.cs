using System;
using System.Collections.Generic;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.Director
{
    /// <summary>An event that wasn't picked, and why.</summary>
    public readonly struct PassedOver
    {
        public readonly IStationEvent Event;
        public readonly string Reason;

        public PassedOver(IStationEvent stationEvent, string reason)
        {
            Event = stationEvent;
            Reason = reason;
        }
    }

    /// <summary>What happened to the events so far this round.</summary>
    public sealed class EventHistory
    {
        private readonly Dictionary<string, int> _count = new();
        private readonly Dictionary<string, float> _last = new();
        private readonly Dictionary<string, (float Until, string Why)> _leftOut = new();

        // The same without what only pretended.
        private readonly Dictionary<string, int> _realCount = new();
        private readonly Dictionary<string, float> _realLast = new();

        public int CountOf(string family) => _count.GetValueOrDefault(family);

        public void Started(IStationEvent stationEvent, float now, bool shadow = false)
        {
            string family = stationEvent.Family;
            _count[family] = CountOf(family) + 1;
            _last[family] = now;
            if (!shadow)
            {
                _realCount[family] = _realCount.GetValueOrDefault(family) + 1;
                _realLast[family] = now;
            }
        }

        /// <summary>Shadow mode is over: an event that never happened doesn't use up its share.</summary>
        public void ForgetPretended()
        {
            Restore(_count, _realCount);
            Restore(_last, _realLast);
        }

        /// <summary>It isn't tried again for a while; <paramref name="why"/> is what the log says meanwhile.</summary>
        public void LeaveOut(IStationEvent stationEvent, float now, string why) =>
            _leftOut[stationEvent.Id] = (now + DirectorTuning.NoTargetRest, why);

        /// <summary>Why it may not come again yet; null when it may.</summary>
        public string Refuses(IStationEvent stationEvent, float now)
        {
            if (CountOf(stationEvent.Family) >= stationEvent.MaxPerRound)
            {
                return "it had its share this round";
            }

            if (_last.TryGetValue(stationEvent.Family, out float last) && now - last < stationEvent.MinGap)
            {
                return "it was here not long ago";
            }

            return _leftOut.TryGetValue(stationEvent.Id, out (float Until, string Why) left) && now < left.Until ? left.Why : null;
        }

        private static void Restore<T>(Dictionary<string, T> all, Dictionary<string, T> real)
        {
            all.Clear();
            foreach ((string family, T value) in real)
            {
                all[family] = value;
            }
        }
    }

    /// <summary>What <see cref="EventPicker"/> goes by.</summary>
    public struct PickContext
    {
        public float Now;
        public StationReading Reading;
        public DirectorWave Wave;
        public StorytellerRules Rules;
        public EventDirectorSettings Settings;
        public EventHistory History;
        public JobDemand Demand;

        /// <summary>What running events hit.</summary>
        public IReadOnlyCollection<StationSystem> Occupied;
    }

    /// <summary>Which event comes next (event-director.md §4).</summary>
    public static class EventPicker
    {
        /// <summary>
        /// Picks one of <paramref name="events"/>, or null. <paramref name="passed"/> gets every other one, with its reason.
        /// Among those that can happen, the ones whose jobs waited longest stay in the draw, and weight decides the rest.
        /// </summary>
        public static IStationEvent Pick(IReadOnlyList<IStationEvent> events, in PickContext context, Random random, List<PassedOver> passed)
        {
            passed.Clear();
            List<IStationEvent> able = new();
            float longest = 0f;
            foreach (IStationEvent stationEvent in events)
            {
                string reason = WhyNot(stationEvent, context);
                if (reason != null)
                {
                    passed.Add(new PassedOver(stationEvent, reason));
                    continue;
                }

                able.Add(stationEvent);
                longest = Math.Max(longest, context.Demand.WaitFor(stationEvent, context.Now));
            }

            if (context.Rules.FavoursTheIdle)
            {
                for (int i = able.Count - 1; i >= 0; i--)
                {
                    if (context.Demand.WaitFor(able[i], context.Now) < longest * DirectorTuning.WaitShare)
                    {
                        passed.Add(new PassedOver(able[i], "others have waited longer for work"));
                        able.RemoveAt(i);
                    }
                }
            }

            IStationEvent picked = Draw(able, random);
            foreach (IStationEvent stationEvent in able)
            {
                if (stationEvent != picked)
                {
                    passed.Add(new PassedOver(stationEvent, "not drawn"));
                }
            }

            return picked;
        }

        /// <summary>Why this event can't come now; null when it can. The cheap reasons first.</summary>
        public static string WhyNot(IStationEvent stationEvent, in PickContext context)
        {
            if (context.Settings.IsDisabled(stationEvent.Family))
            {
                return "switched off";
            }

            if (context.Settings.Mode == DirectorMode.On && !stationEvent.CanAct)
            {
                return "it can't act yet";
            }

            return context.Wave.Refuses(stationEvent.Size, stationEvent.IsRequest)
                ?? RefusedBySize(stationEvent, context)
                ?? RefusedByCrew(stationEvent, context.Reading)
                ?? context.History.Refuses(stationEvent, context.Now)
                ?? (Contains(context.Occupied, stationEvent.Occupies) ? "another event is on the same system" : null)
                ?? stationEvent.WhyNot(context.Reading);
        }

        /// <summary>Whether the settings, the storyteller and the crew's number leave room for a medium event.</summary>
        public static bool AllowsMedium(in StationReading reading, StorytellerRules rules, in EventDirectorSettings settings) =>
            reading.LivingCrew >= DirectorTuning.SmallCrew
            && rules.Largest >= StationEventSize.Medium && settings.LargestSize >= StationEventSize.Medium;

        private static string RefusedBySize(IStationEvent stationEvent, in PickContext context)
        {
            if (stationEvent.Size > context.Settings.LargestSize)
            {
                return "larger than the server allows";
            }

            return stationEvent.Size > context.Rules.Largest ? "larger than this storyteller sends" : null;
        }

        private static string RefusedByCrew(IStationEvent stationEvent, in StationReading reading)
        {
            int needed = Math.Max(stationEvent.MinCrew, stationEvent.Size switch
            {
                StationEventSize.Large => DirectorTuning.LargeEventCrew,
                StationEventSize.Medium => DirectorTuning.SmallCrew,
                _ => 1,
            });
            if (reading.LivingCrew < needed)
            {
                return "too few crew alive";
            }

            return stationEvent.Size != StationEventSize.Small && !reading.IsStaffed(stationEvent.MainJob)
                ? $"no {stationEvent.MainJob} alive" : null;
        }

        private static IStationEvent Draw(List<IStationEvent> able, Random random)
        {
            float total = 0f;
            foreach (IStationEvent stationEvent in able)
            {
                total += stationEvent.Weight;
            }

            float at = (float)random.NextDouble() * total;
            foreach (IStationEvent stationEvent in able)
            {
                at -= stationEvent.Weight;
                if (at < 0f)
                {
                    return stationEvent;
                }
            }

            return able.Count > 0 ? able[^1] : null;
        }

        private static bool Contains(IReadOnlyCollection<StationSystem> occupied, StationSystem system)
        {
            foreach (StationSystem each in occupied)
            {
                if (each == system)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
