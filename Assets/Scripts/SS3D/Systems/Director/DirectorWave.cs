using SS3D.Systems.Rounds;

namespace SS3D.Systems.Director
{
    /// <summary>Where the round is in the current wave (event-director.md §3).</summary>
    public enum DirectorPhase
    {
        SettlingIn,
        BuildUp,
        Peak,
        Recovery,

        /// <summary>The crew is losing: nothing new.</summary>
        Holding,

        /// <summary>A storyteller without waves: anything at any time.</summary>
        AnythingGoes,

        ShuttleCalled,
        Stopped,
    }

    /// <summary>
    /// The shape of the round (event-director.md §3): settling in, then waves of build-up, peak and recovery until the crew
    /// leaves, with a hold while it is losing. Time drives the waves, never how well the crew is doing.
    /// </summary>
    public sealed class DirectorWave
    {
        private StorytellerRules _rules;
        private int _mediums;
        private bool _peakSpent;
        private float _lastPeakEvent;

        public DirectorWave(StorytellerRules rules, float now)
        {
            _rules = rules;
            Since = now;
        }

        public DirectorPhase Phase { get; private set; } = DirectorPhase.SettlingIn;

        /// <summary>When the phase began.</summary>
        public float Since { get; private set; }

        /// <summary>From 1; it grows when a recovery ends.</summary>
        public int Number { get; private set; } = 1;

        /// <summary>
        /// The hold ran out with the station still in trouble, so small events go on and no peak follows until that is over.
        /// </summary>
        public bool SmallOnly { get; private set; }

        /// <summary>Why the phase changed last.</summary>
        public string Why { get; private set; } = "the round started";

        /// <summary>What the build-up and the rest are stretched by: how often the server wants events.</summary>
        public float Pace { get; set; } = 1f;

        /// <summary>The director was off: what was under way then is long past.</summary>
        public void Restart(float now)
        {
            if (Phase != DirectorPhase.SettlingIn)
            {
                Resume(now, "it was switched on again");
            }
        }

        /// <summary>A storyteller switched mid-round takes over from here.</summary>
        public void Follow(StorytellerRules rules, float now)
        {
            if (_rules == rules)
            {
                return;
            }

            _rules = rules;
            if (Phase is DirectorPhase.BuildUp or DirectorPhase.Peak or DirectorPhase.Recovery or DirectorPhase.AnythingGoes)
            {
                Enter(rules.HasWaves ? DirectorPhase.BuildUp : DirectorPhase.AnythingGoes, now, "the storyteller changed");
            }
        }

        /// <summary>Moves on when it is time. Returns whether the phase changed.</summary>
        /// <param name="eventsRunning">Medium or large events that aren't over.</param>
        /// <param name="canPeak">The settings and the crew's size allow a medium event at all.</param>
        public bool Step(float now, in Tension tension, in StationReading reading, bool eventsRunning, bool canPeak)
        {
            DirectorPhase before = Phase;
            float since = Since;
            float level = tension.Total;
            if (Phase == DirectorPhase.SettlingIn && now < DirectorTuning.SettlingIn)
            {
                return false; // Whatever the shuttle does: nobody has started work yet.
            }

            if (reading.ShuttleHere)
            {
                EnterOnce(DirectorPhase.Stopped, now, "the shuttle is here");
            }
            else if (reading.ShuttleCalled)
            {
                EnterOnce(DirectorPhase.ShuttleCalled, now, "the round is ending");
            }
            else if (Phase is DirectorPhase.ShuttleCalled or DirectorPhase.Stopped)
            {
                Rest(now, "the shuttle was recalled");
            }
            else if (Phase == DirectorPhase.SettlingIn)
            {
                Resume(now, "the crew has settled in");
            }
            else if (Phase == DirectorPhase.Holding)
            {
                StepHold(now, tension);
            }
            else if (tension.IsMaximum || (level >= _rules.HoldTension && !SmallOnly))
            {
                Enter(DirectorPhase.Holding, now, "the crew is losing");
            }
            else
            {
                StepWave(now, level, eventsRunning, canPeak);
            }

            return Phase != before || since != Since;
        }

        /// <summary>An event starts in this phase, or would.</summary>
        public void Note(StationEventSize size, float now)
        {
            if (Phase != DirectorPhase.Peak)
            {
                return;
            }

            _lastPeakEvent = now;
            _mediums += size == StationEventSize.Medium ? 1 : 0;
            _peakSpent |= size == StationEventSize.Large || _mediums >= DirectorTuning.MediumsPerPeak;
        }

        /// <summary>Why this phase allows nothing at all; null when it allows something.</summary>
        public string Quiet(in Tension tension) => Phase switch
        {
            DirectorPhase.SettlingIn => "settling in",
            DirectorPhase.Holding => "the crew is losing",
            DirectorPhase.Stopped => "the round is ending",
            DirectorPhase.Peak when _peakSpent => "the peak has had its events",
            DirectorPhase.ShuttleCalled when tension.Total >= _rules.HoldTension => "the crew is losing",
            _ => null,
        };

        /// <summary>Why this phase allows no event of that size; null when it does.</summary>
        public string Refuses(StationEventSize size, bool request) => Phase switch
        {
            DirectorPhase.BuildUp when SmallOnly && request => "small events only for now",
            DirectorPhase.BuildUp when size != StationEventSize.Small => "too large for a build-up",
            DirectorPhase.Peak when request || size == StationEventSize.Small => "too small for a peak",
            DirectorPhase.Peak when size == StationEventSize.Large && Number < DirectorTuning.LargeFromWave => "too large for the first wave",
            DirectorPhase.Peak when size == StationEventSize.Large && _mediums > 0 => "the peak already had a medium event",
            DirectorPhase.Recovery when !request => "requests only while recovering",
            DirectorPhase.ShuttleCalled when request => "no requests once the shuttle is called",
            DirectorPhase.ShuttleCalled when size != StationEventSize.Small => "too large once the shuttle is called",
            _ => null,
        };

        private void StepHold(float now, in Tension tension)
        {
            if (tension.IsMaximum)
            {
                return;
            }

            if (tension.Total < _rules.PeakTension)
            {
                Rest(now, "the worst is over");
            }
            else if (now - Since >= _rules.LongestHold)
            {
                Resume(now, "it held back long enough");
                SmallOnly = _rules.HasWaves;
            }
        }

        private void StepWave(float now, float level, bool eventsRunning, bool canPeak)
        {
            float lasted = now - Since;
            switch (Phase)
            {
                case DirectorPhase.BuildUp when SmallOnly:
                    if (level < _rules.PeakTension)
                    {
                        Rest(now, "the worst is over");
                    }

                    break;
                case DirectorPhase.BuildUp when level >= _rules.PeakTension:
                    // The station made its own peak: adding events to it would be piling on.
                    Enter(DirectorPhase.Peak, now, "tension peaked by itself");
                    _peakSpent = true;
                    break;
                case DirectorPhase.BuildUp when lasted >= _rules.LongestBuildUp * Pace:
                    if (canPeak)
                    {
                        Enter(DirectorPhase.Peak, now, "it is time for something bigger");
                    }
                    else
                    {
                        Rest(now, "nothing bigger is allowed");
                    }

                    break;
                case DirectorPhase.Peak when !eventsRunning && level < _rules.PeakTension
                    && (_peakSpent || now - _lastPeakEvent >= DirectorTuning.PeakPatience):
                    Rest(now, "the peak has played out");
                    break;
                case DirectorPhase.Recovery:
                    StepRecovery(now, level, lasted);
                    break;
            }
        }

        private void StepRecovery(float now, float level, float lasted)
        {
            float rest = _rules.RestAfter(Number) * Pace;
            bool calm = level <= _rules.CalmTension;
            if (lasted < rest || (!calm && lasted < rest + _rules.LongestHold))
            {
                return;
            }

            Number++;
            Resume(now, calm ? "the station is calm" : "it held back long enough");
            SmallOnly = level >= _rules.PeakTension;
        }

        private void Resume(float now, string why) =>
            Enter(_rules.HasWaves ? DirectorPhase.BuildUp : DirectorPhase.AnythingGoes, now, why);

        /// <summary>A recovery, or for a storyteller without waves straight on.</summary>
        private void Rest(float now, string why)
        {
            if (_rules.HasWaves)
            {
                Enter(DirectorPhase.Recovery, now, why);
            }
            else
            {
                Resume(now, why);
            }
        }

        private void EnterOnce(DirectorPhase phase, float now, string why)
        {
            if (Phase != phase)
            {
                Enter(phase, now, why);
            }
        }

        private void Enter(DirectorPhase phase, float now, string why)
        {
            Phase = phase;
            Since = now;
            Why = why;
            SmallOnly = false;
            _mediums = 0;
            _peakSpent = false;
            _lastPeakEvent = now;
        }
    }
}
