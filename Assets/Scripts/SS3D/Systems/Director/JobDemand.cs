using System;
using System.Collections.Generic;

namespace SS3D.Systems.Director
{
    /// <summary>How long each staffed job has waited since it last had something to do (event-director.md §4).</summary>
    public sealed class JobDemand
    {
        /// <summary>What the wait of a job that an event only may give work to counts for, next to its main job's.</summary>
        private const float SideJobShare = 0.5f;

        // Jobs whose work the reading shows, whatever caused it.
        private const string Doctor = "Doctor";
        private const string Security = "Security";

        private readonly Dictionary<string, float> _since = new();
        private readonly Dictionary<string, int> _work = new();
        private readonly List<string> _gone = new();

        /// <summary>Events each job got this round as their main job, for the log.</summary>
        public IReadOnlyDictionary<string, int> Work => _work;

        /// <summary>
        /// A job starts waiting when someone takes it, and stops when nobody in it is alive. Patients and hostile creatures keep
        /// the wait of who deals with them at zero.
        /// </summary>
        public void Step(float now, in StationReading reading)
        {
            if (reading.Jobs != null)
            {
                foreach (string job in reading.Jobs.Keys)
                {
                    if (reading.IsStaffed(job) && _since.TryAdd(job, now))
                    {
                        _work.TryAdd(job, 0);
                    }
                }
            }

            _gone.Clear();
            foreach (string job in _since.Keys)
            {
                if (!reading.IsStaffed(job))
                {
                    _gone.Add(job);
                }
            }

            foreach (string job in _gone)
            {
                _since.Remove(job);
            }

            if (reading.Critical + reading.Downed > 0)
            {
                Busy(Doctor, now);
            }

            if (reading.HostilesNearCrew > 0)
            {
                Busy(Security, now);
            }
        }

        /// <summary>
        /// How long the event's main job has waited, or a side job at half its wait if that is longer: a shower of meteors is for
        /// the Engineer, and only may hurt someone. 0 when none is staffed.
        /// </summary>
        public float WaitFor(IStationEvent stationEvent, float now)
        {
            float longest = 0f;
            foreach (string job in stationEvent.Jobs)
            {
                if (_since.TryGetValue(job, out float since))
                {
                    longest = Math.Max(longest, (now - since) * (job == stationEvent.MainJob ? 1f : SideJobShare));
                }
            }

            return longest;
        }

        /// <summary>
        /// An event for <paramref name="mainJob"/> began. Its side jobs go on waiting: whether it gives them anything to do only
        /// shows later (<see cref="Step"/>).
        /// </summary>
        public void Serve(string mainJob, float now)
        {
            if (_since.ContainsKey(mainJob))
            {
                _since[mainJob] = now;
                _work[mainJob]++;
            }
        }

        private void Busy(string job, float now)
        {
            if (_since.ContainsKey(job))
            {
                _since[job] = now;
            }
        }
    }
}
