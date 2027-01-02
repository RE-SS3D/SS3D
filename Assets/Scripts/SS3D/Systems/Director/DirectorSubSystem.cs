using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Coimbra.Services.Events;
using FishNet;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Rounds;
using SS3D.Systems.Rounds.Events;

namespace SS3D.Systems.Director
{
    /// <summary>
    /// Server: the event director (event-director.md). Once a second of a running round it reads the station
    /// (<see cref="StationSense"/>) and lets that round's <see cref="DirectorRun"/> decide. Plain and process-wide
    /// (SystemsBootstrap); it syncs nothing. Nothing in the game calls it but the console, so it can be left out.
    /// </summary>
    [ProcessScoped("decides on the server which station events come; every round has a run of its own")]
    public sealed class DirectorSubSystem : SubSystem
    {
        /// <summary>The <see cref="SimulationClock"/> channel it decides on (<c>SS3D.Clock.director</c>).</summary>
        public const string ChannelName = "director";

        private const float StepSeconds = 1f;
        private const string NoRun = "The director isn't running: no round is on, or it is switched off.";

        private readonly HashSet<string> _watchers = new();
        private SimulationChannel _channel;
        private DirectorRun _run;
        private StationSense _sense;
        private EventDirectorSettings _applied;
        private int _clock;

        /// <summary>It threw this round, so it does nothing more until the next.</summary>
        private bool _broken;

        /// <summary>This round's; null while there is none. Switched off mid-round, it stays (<see cref="DirectorRun.IsOff"/>).</summary>
        public DirectorRun Run => _run;

        private bool IsRunning => _run is { IsOff: false };

        /// <summary>Server: tells this admin what is coming, or stops telling them. Returns whether they are told now.</summary>
        public bool ServerToggleWatch(string ckey)
        {
            if (_watchers.Remove(ckey))
            {
                return false;
            }

            _watchers.Add(ckey);
            return true;
        }

        /// <summary>Server: stops the run's clock, or lets it go on. False when there is no run or it already is so.</summary>
        public bool ServerSetPaused(bool paused)
        {
            if (!IsRunning || _run.Paused == paused)
            {
                return false;
            }

            _run.Paused = paused;
            _run.Journal.Told(_run.Now, paused ? "Paused by an admin" : "Resumed by an admin");
            return true;
        }

        /// <summary>Server: stops the event in its warning. False when none is.</summary>
        public bool ServerCancel() => _run != null && _run.Cancel();

        /// <summary>Server: starts <paramref name="id"/> now. Null when it did, else why not.</summary>
        public string ServerStart(string id)
        {
            IStationEvent stationEvent = StationEvents.Find(id);
            if (stationEvent == null)
            {
                return $"there is no event \"{id}\"";
            }

            return !IsRunning ? "the director isn't running: no round is on, or it is switched off" : _run.StartByHand(stationEvent);
        }

        /// <summary>What the wave, the tension and the next pick look like, for an admin.</summary>
        public string Describe()
        {
            if (!IsRunning)
            {
                return _broken ? "The director stopped after an error; see the server log. It is back next round." : NoRun;
            }

            StringBuilder text = new();
            EventDirectorSettings settings = _run.Settings;
            text.Append(_run.TellerName).Append(settings.Mode == DirectorMode.Shadow ? ", shadow mode" : string.Empty)
                .Append(_run.Paused ? ", paused" : string.Empty)
                .Append($". {DirectorJournal.Clock(_run.Now)} into the round, wave {_run.Wave.Number}, {_run.Wave.Phase} for ")
                .Append(DirectorJournal.Clock(_run.Now - _run.Wave.Since)).Append(": ").AppendLine(_run.Wave.Why);
            text.Append("Tension ").AppendLine(_run.Tension.ToString());
            foreach (DirectedEvent running in _run.Active)
            {
                text.Append(running.IsComing ? $"Announced, starts in {DirectorJournal.Clock(running.At - _run.Now)}" : $"Under way for {DirectorJournal.Clock(_run.Now - running.At)}")
                    .Append($": {running.Event.Id}, ").AppendLine(running.Plan.ToString());
            }

            if (_run.Pending != null)
            {
                text.Append($"Coming in {DirectorJournal.Clock(_run.Pending.At - _run.Now)}: {_run.Pending.Event.Id}, ")
                    .Append(_run.Pending.Plan);
                return text.ToString();
            }

            string quiet = _run.Wave.Quiet(_run.Tension);
            text.AppendLine(quiet == null ? $"Next pick in {DirectorJournal.Clock(_run.UntilNextPick)}" : $"No picks: {quiet}");
            (IReadOnlyList<IStationEvent> able, IReadOnlyList<PassedOver> passed) = _run.Consider();
            text.Append("Possible, longest wait first: ").AppendLine(able.Count == 0 ? "none" : string.Join(", ", able.Select(each => each.Id)));
            text.Append("Not now: ").Append(DirectorJournal.Join(passed));
            return text.ToString();
        }

        protected override void OnStart()
        {
            base.OnStart();
            AddHandle(RoundStateUpdated.AddListener(HandleRoundStateUpdated));
        }

        protected override void OnDestroyed()
        {
            Unhook();
            base.OnDestroyed();
        }

        private void Update()
        {
            // As NpcSubSystem: on the clock while a server runs, off it when that stops.
            bool server = InstanceFinder.IsServerStarted;
            if (server && _channel == null)
            {
                _channel = SimulationClock.GetOrCreate(ChannelName, StepSeconds, pausedByWorldSuspension: true);
                _channel.Subscribe(HandleTick);
            }
            else if (!server && _channel != null)
            {
                Unhook();
            }
        }

        private void Unhook()
        {
            EndRun();
            _broken = false;
            _watchers.Clear();
            if (_channel != null)
            {
                _channel.Unsubscribe(HandleTick);
                _channel = null;
            }
        }

        private void HandleRoundStateUpdated(ref EventContext context, in RoundStateUpdated e)
        {
            if (e.RoundState != RoundState.Ongoing)
            {
                EndRun();
                _broken = false;
            }
        }

        private void HandleTick()
        {
            if (_broken)
            {
                return;
            }

            // Other systems share this clock: an error here must not stop them, nor repeat every second.
            try
            {
                Step();
            }
            catch (Exception exception)
            {
                _broken = true;
                Log.Error(this, exception, "The event director stopped for this round", Logs.ServerOnly);
                EndRun();
            }
        }

        private void Step()
        {
            if (!SubSystems.TryGet(out RoundSubSystem rounds) || rounds.CurrentRoundState != RoundState.Ongoing
                || !SubSystems.TryGet(out ServerSettingsService service))
            {
                EndRun();
                return;
            }

            _sense ??= new StationSense();
            _sense.NoteOldPipes();
            if (rounds.Holds.ClockHeld || (_run == null && service.Current.EventDirector.Mode == DirectorMode.Off))
            {
                return;
            }

            ServerSettings settings = service.Current;
            int clock = rounds.CurrentTimerSeconds;
            if (_run == null)
            {
                _applied = settings.EventDirector;
                _run = new DirectorRun(StationEvents.All, _applied, Environment.TickCount, clock);
                _run.Journal.Announced += TellWatchers;
                _run.StationTold += TellStation;
                _clock = clock;
            }
            else if (!_applied.Equals(settings.EventDirector))
            {
                _applied = settings.EventDirector;
                _run.Apply(_applied);
            }

            // The round's own clock, so that a pause of the round pauses the director too.
            int passed = Math.Max(0, clock - _clock);
            _clock = clock;
            _run.Step(passed, _sense.Read(clock, StationSense.SecondsLeft(rounds, settings.RoundLengthMinutes)));
        }

        private void EndRun()
        {
            _sense = null;
            if (_run == null)
            {
                return;
            }

            _run.Journal.Announced -= TellWatchers;
            _run.StationTold -= TellStation;
            _run.End();
            _run = null;
        }

        private static void TellStation(StationNews news)
        {
            if (SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.SendAnnouncement(news.Text, news.Sound, isSoundSpeech: true);
            }
        }

        private void TellWatchers(string text)
        {
            if (_watchers.Count == 0 || !SubSystems.TryGet(out PlayerSubSystem players) || !SubSystems.TryGet(out CommsSubSystem comms))
            {
                return;
            }

            foreach (string ckey in _watchers)
            {
                Player player = players.GetPlayer(ckey);
                if (player != null && ServerSettingsService.IsAdministrator(player.Owner))
                {
                    comms.SendOocNoticeTo(player.Owner, $"Director: {text}");
                }
            }
        }
    }
}
