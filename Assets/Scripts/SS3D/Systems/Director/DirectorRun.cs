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

        /// <summary>The station was told of it, and it hasn't started yet (<see cref="IStationEvent.Lead"/>).</summary>
        public bool IsComing { get; internal set; }

        public IStationEvent Event { get; }

        public EventPlan Plan { get; }

        /// <summary>It only pretends: nothing happens on the station.</summary>
        public bool Shadow { get; }

        /// <summary>When its admins' warning is over; once under way, when it starts or started.</summary>
        public float At { get; internal set; }
    }

    /// <summary>
    /// The director of one round: it reads the station once a second, moves the wave on, and picks, starts and ends events.
    /// Plain C# that touches no scene but through the events it is given, so tests run a whole round in an instant.
    /// </summary>
    public sealed class DirectorRun
    {
        private const string NothingToHit = "it found nothing to hit just now";

        private readonly IReadOnlyList<IStationEvent> _events;
        private readonly Random _random;
        private readonly EventHistory _history = new();
        private readonly JobDemand _demand = new();
        private readonly List<DirectedEvent> _active = new();
        private readonly HashSet<StationSystem> _occupied = new();
        private readonly List<PassedOver> _passed = new();

        /// <summary>Events whose <see cref="IStationEvent.RoundChance"/> didn't come up.</summary>
        private readonly HashSet<string> _notThisRound = new();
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
            Teller = Drawn(settings.Storyteller);
            _rules = StorytellerRules.For(Teller);
            foreach (IStationEvent stationEvent in events)
            {
                if (stationEvent.RoundChance < 1f && _random.NextDouble() >= stationEvent.RoundChance)
                {
                    _notThisRound.Add(stationEvent.Id);
                }
            }

            Now = now;
            Wave = new DirectorWave(_rules, now) { Pace = DirectorTuning.GapFactor(settings.Frequency) };
            Journal = new DirectorJournal();
            Journal.RoundBegan(now, seed, TellerName, Shadow);
        }

        /// <summary>What Central Command says as an event starts on the station, or is over.</summary>
        public event Action<StationNews> StationTold;

        /// <summary>Seconds into the round, less what it was paused.</summary>
        public float Now { get; private set; }

        /// <summary>An admin stopped it: its clock stands still with everything on it.</summary>
        public bool Paused { get; set; }

        public EventDirectorSettings Settings { get; private set; }

        /// <summary>Who tells this round: the one set, or the one drawn when that is <see cref="Storyteller.Random"/>.</summary>
        public Storyteller Teller { get; private set; }

        /// <summary>For admins: "Ian", or "Ian (Random)" when drawn. Players are told only what is set.</summary>
        public string TellerName => Settings.Storyteller == Storyteller.Random
            ? $"{StorytellerText.NameOf(Teller)} ({StorytellerText.NameOf(Storyteller.Random)})" : StorytellerText.NameOf(Teller);

        public DirectorWave Wave { get; }

        public Tension Tension { get; private set; }

        public DirectorJournal Journal { get; }

        public JobDemand Demand => _demand;

        /// <summary>Picked, and still in its warning; null for none.</summary>
        public DirectedEvent Pending { get; private set; }

        public IReadOnlyList<DirectedEvent> Active => _active;

        /// <summary>Seconds until it looks for the next event, if the wave allows one then.</summary>
        public float UntilNextPick => Math.Max(0f, _nextPick - Now);

        /// <summary>Switched off during the round. It only sees running events to their end, and knows what came before when it is switched on again.</summary>
        public bool IsOff => Settings.Mode == DirectorMode.Off;

        private bool Shadow => Settings.Mode == DirectorMode.Shadow;

        /// <summary>The storyteller itself, or for Random one of the others, each as likely.</summary>
        private Storyteller Drawn(Storyteller storyteller) =>
            storyteller == Storyteller.Random ? (Storyteller)_random.Next((int)Storyteller.Random) : storyteller;

        /// <summary>New server settings, from now on. Random keeps the storyteller it drew, until the next round.</summary>
        public void Apply(in EventDirectorSettings settings)
        {
            DirectorMode before = Settings.Mode;
            bool newTeller = settings.Storyteller != Settings.Storyteller;
            if (newTeller)
            {
                Teller = Drawn(settings.Storyteller);
            }

            Settings = settings;
            Wave.Pace = DirectorTuning.GapFactor(settings.Frequency);
            _rules = StorytellerRules.For(Teller);
            Wave.Follow(_rules, Now);
            if (newTeller)
            {
                ScheduleNext(1f);
                Journal.Changed(Now, $"{TellerName} takes over");
            }

            if (before != Settings.Mode)
            {
                ChangeMode(before);
            }
        }

        public void Step(float seconds, in StationReading reading)
        {
            // Paused too: an event started by hand goes by who is there now.
            _reading = reading;
            if (Paused)
            {
                return;
            }

            Now += seconds;
            _demand.Step(Now, reading);
            StepEvents();
            if (IsOff)
            {
                return;
            }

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

            _history.LeaveOut(Pending.Event, Now, "an admin cancelled it just now");
            Drop("an admin cancelled it");
            return true;
        }

        /// <summary>
        /// An admin starts <paramref name="stationEvent"/> at once, whatever the wave, the mode and the caps say. Null when it did,
        /// else why not. It counts as any other: for its cap, its jobs and the wave.
        /// </summary>
        public string StartByHand(IStationEvent stationEvent)
        {
            if (!stationEvent.CanAct)
            {
                return $"{stationEvent.Id} can't act yet: it is only described";
            }

            string whyNot = stationEvent.WhyNot(_reading);
            if (whyNot != null || !stationEvent.TryPlan(_reading, _random, out EventPlan plan, out whyNot))
            {
                return whyNot;
            }

            whyNot = Begin(new DirectedEvent(stationEvent, plan, false, Now));
            if (whyNot == null)
            {
                Journal.Told(Now, $"An admin started {stationEvent.Id}: {plan}");
            }

            return whyNot;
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
                _history.LeaveOut(picked, Now, NothingToHit);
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
            reason = Begin(started);
            if (reason != null)
            {
                _history.LeaveOut(started.Event, Now, NothingToHit);
                Drop(reason);
                return;
            }

            Pending = null;
            ScheduleNext(1f);
        }

        /// <summary>
        /// It is under way, for real or in shadow: started, or announced when the station gets time to prepare. Null when it is,
        /// else why not.
        /// </summary>
        private string Begin(DirectedEvent started)
        {
            started.IsComing = started.Event.Lead > 0f;
            started.At = Now + started.Event.Lead;
            string whyNot = started.IsComing || started.Shadow ? null : started.Event.Start(started.Plan);
            if (whyNot != null)
            {
                return whyNot;
            }

            _active.Add(started);
            _history.Started(started.Event, Now, started.Shadow);
            _demand.Serve(started.Event.MainJob, Now);
            Wave.Note(started.Event.Size, Now);
            Journal.Started(Now, started.Event, started.Shadow);
            Tell(started, started.Event.AnnouncementOf(started.Plan));
            return null;
        }

        private void Tell(DirectedEvent about, StationNews news)
        {
            if (!about.Shadow && news != null)
            {
                StationTold?.Invoke(news);
            }
        }

        private void StepEvents()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                DirectedEvent running = _active[i];
                if (running.IsComing)
                {
                    if (Now >= running.At && Arrive(running) is { } whyNot)
                    {
                        _active.RemoveAt(i);
                        Journal.Dropped(Now, running.Event, whyNot);
                    }

                    continue;
                }

                if (!running.Shadow)
                {
                    running.Event.Step(running.Plan, Now - running.At);
                }

                float lasted = Now - running.At;
                bool over = running.Shadow
                    ? lasted >= DirectorTuning.NominalSeconds(running.Event.Size)
                    : lasted >= DirectorTuning.LongestOccupation || running.Event.IsOver(running.Plan);
                if (over)
                {
                    _active.RemoveAt(i);
                    Journal.Over(Now, running.Event, lasted, running.Shadow);
                    Tell(running, running.Event.EndAnnouncement);
                }
            }
        }

        /// <summary>The crew's time to prepare is over. Null when it started, else why not.</summary>
        private static string Arrive(DirectedEvent coming)
        {
            coming.IsComing = false;
            return coming.Shadow ? null : coming.Event.Start(coming.Plan);
        }

        private void Drop(string why)
        {
            Journal.Dropped(Now, Pending.Event, why);
            Pending = null;

            // A peak has no time for a whole gap: it would be over with nothing in it.
            ScheduleNext(Wave.Phase == DirectorPhase.Peak ? 0f : 1f);
        }

        private void ChangeMode(DirectorMode before)
        {
            // What only pretended can't go on as real trouble, and a pick made in one mode isn't started in the other.
            if (Pending != null)
            {
                Drop("the director's mode changed");
            }

            if (before == DirectorMode.Shadow)
            {
                _active.RemoveAll(running => running.Shadow);
                _history.ForgetPretended();
            }
            else if (before == DirectorMode.Off)
            {
                Wave.Restart(Now);
            }

            ScheduleNext(1f);
            Journal.Changed(Now, $"The director is now: {Settings.Mode}");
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
                Demand = _demand, Occupied = _occupied, NotThisRound = _notThisRound,
            };
        }
    }
}
