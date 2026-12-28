using System.Collections.Generic;

namespace SS3D.Systems.Director
{
    /// <summary>How long each staffed job has waited since an event last gave it something to do (event-director.md §4).</summary>
    public sealed class JobDemand
    {
        private readonly Dictionary<string, float> _since = new();
        private readonly Dictionary<string, int> _work = new();
        private readonly List<string> _gone = new();

        /// <summary>Events each job got this round, for the log: most of the first set is the Engineer's.</summary>
        public IReadOnlyDictionary<string, int> Work => _work;

        /// <summary>A job starts waiting when someone takes it, and stops when nobody in it is alive.</summary>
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
        }

        /// <summary>The longest wait among the event's staffed jobs; 0 when none is staffed.</summary>
        public float WaitFor(IStationEvent stationEvent, float now)
        {
            float longest = 0f;
            foreach (string job in stationEvent.Jobs)
            {
                if (_since.TryGetValue(job, out float since) && now - since > longest)
                {
                    longest = now - since;
                }
            }

            return longest;
        }

        public void Serve(IStationEvent stationEvent, float now)
        {
            foreach (string job in stationEvent.Jobs)
            {
                if (_since.ContainsKey(job))
                {
                    _since[job] = now;
                    _work[job]++;
                }
            }
        }
    }
}
