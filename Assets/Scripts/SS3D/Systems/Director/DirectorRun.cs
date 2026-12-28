using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.Director
{
    /// <summary>An event that was picked: waiting out its warning, or under way.</summary>
    public sealed class DirectedEvent
    {
        public DirectedEvent(IStationEvent stationEvent, EventPlan plan, bool shadow, float at)
        {
            Event = stationEvent;
            Plan = plan;
            Shadow = shadow;
            At = at;
        }

        public IStationEvent Event { get; }

        public EventPlan Plan { get; }

        /// <summary>It only pretends: nothing happens on the station.</summary>
        public bool Shadow { get; }

        /// <summary>When it starts, or started.</summary>
        public float At { get; }
    }

    /// <summary>
    /// The director of one round: it reads the station once a second, moves the wave on, and picks, starts and ends events.
    /// Plain C# that touches no scene but through the events it is given, so tests run a whole round in an instant.
    /// </summary>
    public sealed class DirectorRun
    {
        private readonly IReadOnlyList<IStationEvent> _events;
        private readonly Random _random;
        private readonly EventHistory _history = new();
        private readonly JobDemand _demand = new();
        private readonly List<DirectedEvent> _active = new();
        private readonly HashSet<StationSystem> _occupied = new();
        private readonly List<PassedOver> _passed = new();
        private StorytellerRules _rules;
        private StationReading _reading;
        private float _nextPick;
        private float _nextTensionLine;
        private string _lastNothing;

        public DirectorRun(IReadOnlyList<IStationEvent> events, in EventDirectorSettings settings, int seed, float now)
        {
            _events = events;
            _random = new Random(seed);
            Settings = settings;
            _rules = StorytellerRules.For(settings.Storyteller);
            Now = now;
            Wave = new DirectorWave(_rules, now);
            Journal = new DirectorJournal();
            Journal.RoundBegan(now, seed, StorytellerText.NameOf(settings.Storyteller), Shadow);
        }

        /// <summary>Seconds into the round, less what it was paused.</summary>
        public float Now { get; private set; }

        /// <summary>An admin stopped it: its clock stands still with everything on it.</summary>
        public bool Paused { get; set; }

        public EventDirectorSettings Settings { get; private set; }

        public DirectorWave Wave { get; }

        public Tension Tension { get; private set; }

        public DirectorJournal Journal { get; }

        public JobDemand Demand => _demand;

        /// <summary>Picked, and still in its warning; null for none.</summary>
        public DirectedEvent Pending { get; private set; }

        public IReadOnlyList<DirectedEvent> Active => _active;

        /// <summary>Seconds until it looks for the next event, if the wave allows one then.</summary>
        public float UntilNextPick => Math.Max(0f, _nextPick - Now);

        private bool Shadow => Settings.Mode != DirectorMode.On;

        /// <summary>New server settings, from now on.</summary>
        public void Apply(in EventDirectorSettings settings)
        {
            bool wasShadow = Shadow;
            Settings = settings;
            _rules = StorytellerRules.For(settings.Storyteller);
            Wave.Follow(_rules, Now);
            if (wasShadow == Shadow)
            {
                return;
            }

            // What only pretended can't go on as real trouble, and a pick made in one mode isn't started in the other.
            _active.RemoveAll(running => running.Shadow);
            Pending = null;
            ScheduleNext(1f);
            Journal.Told(Now, Shadow ? "Shadow mode is on" : "Shadow mode is off");
        }

        public void Step(float seconds, in StationReading reading)
        {
            if (Paused)
            {
                return;
            }

            Now += seconds;
            _reading = reading;
            _demand.Step(Now, reading);
            EndEvents();
            Tension = Tension.Of(reading, Pretended());

            bool canPeak = EventPicker.AllowsMedium(reading, _rules, Settings);
            if (Wave.Step(Now, Tension, reading, _active.Any(running => running.Event.Size != StationEventSize.Small), canPeak))
            {
                Journal.Phase(Now, Wave, Tension);
                _nextTensionLine = Now + DirectorTuning.TensionLineGap;
                _lastNothing = null;
                ScheduleNext(Wave.Phase == DirectorPhase.Peak ? 0f : 0.5f);
            }
            else if (Now >= _nextTensionLine)
            {
                Journal.Tension(Now, Wave, Tension);
                _nextTensionLine = Now + DirectorTuning.TensionLineGap;
            }

            if (Pending != null)
            {
                StepPending();
            }
            else if (Now >= _nextPick && Wave.Quiet(Tension) == null)
            {
                TryPick();
            }
        }

        /// <summary>An admin stops the event in its warning. It doesn't count as having happened.</summary>
        public bool Cancel()
        {
            if (Pending == null)
            {
                return false;
            }

            Drop("an admin cancelled it");
            return true;
        }

        /// <summary>What it would pick from now, and what it would pass over: for <c>director status</c>.</summary>
        public (IReadOnlyList<IStationEvent> Able, IReadOnlyList<PassedOver> Passed) Consider()
        {
            PickContext context = Context();
            List<IStationEvent> able = new();
            List<PassedOver> passed = new();
            foreach (IStationEvent stationEvent in _events)
            {
                string reason = EventPicker.WhyNot(stationEvent, context);
                if (reason == null)
                {
                    able.Add(stationEvent);
                }
                else
                {
                    passed.Add(new PassedOver(stationEvent, reason));
                }
            }

            able.Sort((a, b) => _demand.WaitFor(b, Now).CompareTo(_demand.WaitFor(a, Now)));
            return (able, passed);
        }

        /// <summary>The round is over.</summary>
        public void End() => Journal.RoundOver(Now, Wave.Number, _demand.Work);

        private void TryPick()
        {
            IStationEvent picked = EventPicker.Pick(_events, Context(), _random, _passed);
            if (picked == null)
            {
                // Once per set of reasons: it asks again every few seconds.
                string reasons = DirectorJournal.Join(_passed);
                if (reasons != _lastNothing)
                {
                    _lastNothing = reasons;
                    Journal.NothingToPick(Now, Wave, _passed);
                }

                _nextPick = Now + DirectorTuning.RetryGap;
                return;
            }

            if (!picked.TryPlan(_reading, _random, out EventPlan plan, out string whyNot))
            {
                Journal.NoTarget(Now, picked, whyNot);
                _history.FoundNoTarget(picked, Now);
                return;
            }

            _lastNothing = null;
            Pending = new DirectedEvent(picked, plan, Shadow, Now + DirectorTuning.Warning);
            Journal.Picked(Now, picked, plan, Shadow, Tension, _passed);
        }

        private void StepPending()
        {
            // The station moved on in the meantime: the shuttle may be called, or the generator already off.
            string reason = Wave.Quiet(Tension) ?? EventPicker.WhyNot(Pending.Event, Context());
            if (reason != null)
            {
                Drop(reason);
                return;
            }

            if (Now < Pending.At)
            {
                return;
            }

            DirectedEvent started = Pending;
            Pending = null;
            _active.Add(started);
            _history.Started(started.Event, Now);
            _demand.Serve(started.Event, Now);
            Wave.Note(started.Event.Size, Now);
            Journal.Started(Now, started.Event, started.Shadow);
            ScheduleNext(1f);
        }

        private void EndEvents()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                DirectedEvent running = _active[i];
                float lasted = Now - running.At;
                float lasts = running.Shadow ? DirectorTuning.NominalSeconds(running.Event.Size) : DirectorTuning.LongestOccupation;
                if (lasted >= lasts)
                {
                    _active.RemoveAt(i);
                    Journal.Over(Now, running.Event, lasted, running.Shadow);
                }
            }
        }

        private void Drop(string why)
        {
            Journal.Dropped(Now, Pending.Event, why);
            Pending = null;
            ScheduleNext(1f);
        }

        private float Pretended() =>
            _active.Where(running => running.Shadow).Sum(running => DirectorTuning.NominalTension(running.Event.Size));

        private void ScheduleNext(float share)
        {
            float gap = _rules.MinGap + ((float)_random.NextDouble() * (_rules.MaxGap - _rules.MinGap));
            gap *= DirectorTuning.GapFactor(Settings.Frequency);
            if (_reading.LivingCrew < DirectorTuning.SmallCrew)
            {
                gap *= DirectorTuning.SmallCrewGap;
            }

            _nextPick = Now + (gap * share);
        }

        private PickContext Context()
        {
            _occupied.Clear();
            foreach (DirectedEvent running in _active)
            {
                _occupied.Add(running.Event.Occupies);
            }

            return new PickContext
            {
                Now = Now, Reading = _reading, Wave = Wave, Rules = _rules, Settings = Settings, History = _history,
                Demand = _demand, Occupied = _occupied,
            };
        }
    }
}
