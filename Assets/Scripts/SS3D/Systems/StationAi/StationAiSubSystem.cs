using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Coimbra.Services.Events;
using FishNet;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.Persistence;
using SS3D.Data.Management;
using SS3D.Logging;
using SS3D.Systems.Area;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.Events;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.IdAccess;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Roles;
using SS3D.Systems.Rounds;
using SS3D.Systems.Rounds.Events;
using SS3D.Systems.StructuralDamage;
using UnityEngine;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Server: puts a language model in the station AI's place for a round (ai-cyborgs.md, station-ai effort). Hands the
    /// <see cref="StationAiMind"/> what the radio carries and says what it decides. Plain and process-wide
    /// (SystemsBootstrap); nothing in another folder but the console refers to it.
    /// </summary>
    [ProcessScoped("runs the server's station AI; its mind lives one round")]
    public sealed class StationAiSubSystem : SubSystem, IStationAiBody
    {
        /// <summary>
        /// The channels it hears and speaks on. Never Syndicate or CentCom (it doesn't know they exist), and never OOC,
        /// LOOC, dead chat or admin help: players' own talk isn't sent to an outside service.
        /// </summary>
        private static readonly string[] ChannelIds = { "Public", "Command", "Security", "Medical", "Engineering", "Science", "Supply", "Service" };

        private const string BriefResource = "StationAi/Brief";
        private const string WordsResource = "StationAi/BlockedWords";
        private const string OddLawsResource = "StationAi/OddLaws";

        /// <summary>Seconds before someone it can't hear is told so again.</summary>
        private const double UnheardNoticeSeconds = 60;

        private readonly Dictionary<string, string> _channelNames = new();
        private readonly List<StationAiCrewMember> _crew = new();
        private readonly StationAiConsent _consent = new();
        private readonly Dictionary<string, double> _toldUnheard = new();
        private StationAiConsentLink _consentLink;
        private StationAiConfig _config;
        private StationAiEyes _eyes;
        private AiCore _core;
        private StationAiRecord _record;
        private StationAiDaySpending _today;
        private RoundState _round;
        private double _roundStarted;
        private string _reported;
        private bool _isSpeaking;
        private bool _isWanted;

        /// <summary>US dollars the model may still cost today; the next round has no AI when there are none.</summary>
        private double LeftToday => (_config.DayCapCents / 100d) - Today.Spent;

        private StationAiDaySpending Today => _today ??= new StationAiDaySpending(
            LocalStorage.TryReadRaw(PersistencePaths.StationAiSpending, out string saved) ? saved : null, SaveToday, () => DateTime.UtcNow);

        /// <summary>This round's AI; null when there is none.</summary>
        public StationAiMind Mind { get; private set; }

        public IReadOnlyList<StationAiCrewMember> Crew
        {
            get
            {
                _crew.Clear();
                if (!SubSystems.TryGet(out RoleSubSystem roles)) return _crew;
                HashSet<string> accounts = SubSystems.TryGet(out PlayerSubSystem players)
                    ? new HashSet<string>(players.OnlinePlayers.Select(player => player.Ckey), StringComparer.OrdinalIgnoreCase)
                    : new HashSet<string>();
                (HashSet<string> unheard, HashSet<string> around) = NamesOfPlayers();
                foreach (CrewManifestEntry entry in roles.Manifest)
                {
                    string account = accounts.Contains(entry.Name) ? entry.Name : null;
                    _crew.Add(new StationAiCrewMember(StationAiText.PublicName(entry.Name, account), entry.Job, !unheard.Contains(entry.Name), around.Contains(entry.Name)));
                }

                return _crew;
            }
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _consentLink = new StationAiConsentLink(HandleConsent);
        }

        protected override void OnStart()
        {
            base.OnStart();
            AddHandle(RoundStateUpdated.AddListener(HandleRoundStateUpdated));
            AddHandle(CommsLineSent.AddListener(HandleCommsLineSent));
            AddHandle(LocalLineSent.AddListener(HandleLocalLineSent));
        }

        protected override void OnDestroyed()
        {
            EndMind();
            _consentLink?.StopListening();
            base.OnDestroyed();
        }

        private void Update()
        {
            _consentLink.TickClient();
            if (!InstanceFinder.IsServerStarted || !SubSystems.TryGet(out ServerSettingsService service))
            {
                EndMind();
                _consent.Clear();
                _config = null;
                _isWanted = false;
                _round = RoundState.Stopped;
                return;
            }

            _consentLink.TickServer();
            ServerSettings settings = service.Current;
            // Switching it on in the lobby reads the key file again: the key is often put in only then.
            if (_config == null || (settings.StationAi && !_isWanted)) _config = StationAiConfig.Load();
            _isWanted = settings.StationAi;
            // The lobby tells players where their radio chat goes before they join, so a round that began without an AI
            // stays without one: those already in it were never told.
            string chatService = settings.StationAi && _config.IsUsable && (Mind != null || LeftToday > 0d) ? _config.Service : string.Empty;
            if (service.ChatService != chatService)
            {
                // A yes was to one service. Cleared before players hear of another, so what they send for it comes after.
                _consent.Clear();
                service.ServerSetChatService(chatService);
            }

            if (!settings.StationAi)
            {
                _reported = null;
                EndMind();
                return;
            }

            ReportProblem();
            if (Mind == null) return;
            Mind.Tick(Time.unscaledTimeAsDouble - _roundStarted);
        }

        /// <summary>Server: takes the AI out of this round, or returns null when it did; else why it couldn't.</summary>
        public string ServerSwitchOff()
        {
            if (Mind == null) return "there is no AI in this round";
            _record.Write("switched off by an admin");
            EndMind();
            return null;
        }

        /// <summary>A sentence for the console: the AI's state, or why there is none.</summary>
        public string Describe()
        {
            if (Mind != null) return FormattableString.Invariant($"{Mind.Describe()} ${Today.Spent:0.00} of ${_config.DayCapCents / 100d:0.00} today.");
            if (!SubSystems.TryGet(out ServerSettingsService service) || !service.Current.StationAi)
                return "There is no AI: it is off in the server settings.";
            if (_config is { IsUsable: false }) return $"There is no AI: {_config.Problem}.";
            if (_config != null && LeftToday <= 0d) return "There is no AI: today's spending cap is reached. It can join again after midnight, UTC.";
            return "There is no AI in this round. It joins when the next round starts.";
        }

        void IStationAiBody.Say(string channel, string text)
        {
            if (!SubSystems.TryGet(out CommsSubSystem comms)) return;
            string id = _channelNames.FirstOrDefault(pair => pair.Value == channel).Key;
            if (id != null) Speak(() => comms.SendDeviceRadio(id, Mind.Character.Name, text));
        }

        bool IStationAiBody.SayAloud(string room, IReadOnlyList<string> accounts, string text, bool isUrgent)
        {
            List<DeviceSpeechSource> mouths = _eyes.Mouths(room, accounts);
            if (mouths.Count == 0 || !SubSystems.TryGet(out CommsSubSystem comms)) return false;
            DeviceSpeechChannel.Send(comms, mouths, Mind.Character.Name, text, isUrgent, _core != null ? _core.VoiceTempo : 1f);
            return true;
        }

        void IStationAiBody.Announce(string text)
        {
            if (SubSystems.TryGet(out CommsSubSystem comms)) Speak(() => comms.SendAnnouncement(text));
        }

        void IStationAiBody.AnnounceAsItself(string text)
        {
            if (SubSystems.TryGet(out CommsSubSystem comms)) Speak(() => comms.SendAnnouncement(text, sender: Mind.Character.Name));
        }

        void IStationAiBody.ShowFace(string face)
        {
            if (_core != null && Enum.TryParse(face, true, out AiCoreFace shown) && shown < AiCoreFace.None) _core.ServerSetFace(shown);
        }

        void IStationAiBody.Record(string line) => _record.Write(line);

        void IStationAiBody.Record(StationAiCallRecord call)
        {
            Today.Add(call.cost);
            _record.Write(call);
        }

        private void SaveToday(object day)
        {
            if (!LocalStorage.SaveObject(PersistencePaths.StationAiSpending, day, true))
                Log.Warning(this, "Can't save what the station AI cost today; a restart forgets it", Logs.ServerOnly);
        }

        /// <summary>Its own words come back through <see cref="HandleCommsLineSent"/>; it has them in its log already.</summary>
        private void Speak(Action send)
        {
            _isSpeaking = true;
            try
            {
                send();
            }
            finally
            {
                _isSpeaking = false;
            }
        }

        private void HandleRoundStateUpdated(ref EventContext context, in RoundStateUpdated e)
        {
            if (!InstanceFinder.IsServerStarted) return;
            RoundState before = _round;
            _round = e.RoundState;
            if (_round == RoundState.Stopped)
            {
                EndMind();
                // The key file may have changed while the server ran.
                _config = StationAiConfig.Load();
            }
            else if (_round == RoundState.Ongoing && before != RoundState.Ongoing)
            {
                StartMind();
            }
        }

        private void HandleCommsLineSent(ref EventContext context, in CommsLineSent e)
        {
            if (Mind == null || _isSpeaking) return;
            CommsMessage message = e.Message;
            // A device and the station have no account, and nobody's words.
            if (e.SenderCkey != null && !_consent.MayHear(e.SenderCkey))
            {
                if (_channelNames.ContainsKey(message.ChannelId)) TellUnheard(e.SenderCkey, message.Text);
                return;
            }

            if (message.Kind == CommsChannelKind.Announcement)
                Mind.HearAnnouncement(message.Text, e.SenderCkey);
            else if (message.Kind == CommsChannelKind.Radio && _channelNames.TryGetValue(message.ChannelId, out string channel))
                Mind.Hear(channel, e.SenderCkey, message.Sender, message.Text);
        }

        private void HandleLocalLineSent(ref EventContext context, in LocalLineSent e)
        {
            if (Mind == null || e.Speaker == null || !e.Speaker.HasMind) return;
            string room = _eyes.RoomHearing(e.Speaker, e.Mode);
            if (room == null) return;
            if (!_consent.MayHear(e.Speaker.Ckey)) TellUnheard(e.Speaker.Ckey, e.Text);
            else Mind.HearAloud(e.Speaker.Ckey, StationAiEyes.NameOf(e.Speaker), room, e.Text);
        }

        private void HandleConsent(string account, bool allows)
        {
            if (_consent.Answer(account, allows, Mind != null)) Mind?.Forget(account);
        }

        /// <summary>Someone who chose not to be heard calls on it: they are told why nobody answers.</summary>
        private void TellUnheard(string account, string text)
        {
            double now = Time.unscaledTimeAsDouble;
            if (string.IsNullOrEmpty(account) || !Mind.IsAddressed(text) || (_toldUnheard.TryGetValue(account, out double told) && now - told < UnheardNoticeSeconds)
                || !SubSystems.TryGet(out CommsSubSystem comms) || !SubSystems.TryGet(out PlayerSubSystem players)
                || players.GetPlayer(account) is not { } player) return;
            _toldUnheard[account] = now;
            comms.SendPrivateFeed(player.Owner, "Station AI", "It can't hear you, because nothing you say is sent to it. You can change that in Settings, under Audio.");
        }

        /// <summary>The characters whose players don't send it their words, and those who are alive with a player.</summary>
        private (HashSet<string> Unheard, HashSet<string> Around) NamesOfPlayers()
        {
            HashSet<string> unheard = new(), around = new();
            if (!SubSystems.TryGet(out PlayerSubSystem players) || !SubSystems.TryGet(out EntitySubSystem entities)) return (unheard, around);
            foreach (Player player in players.OnlinePlayers)
            {
                if (player == null || !entities.TryGetSpawnedEntity(player.Owner, out Entity body) || body.Mind == null) continue;
                if (!_consent.MayHear(player.Ckey)) unheard.Add(body.Mind.DisplayName);
                if (!body.IsGhost && body.TryGetComponent(out HumanHealthController health) && health.Snapshot.State != HealthState.Dead)
                    around.Add(body.Mind.DisplayName);
            }

            return (unheard, around);
        }

        private void StartMind()
        {
            EndMind();
            _config ??= StationAiConfig.Load();
            if (!_config.IsUsable || !SubSystems.TryGet(out ServerSettingsService service) || !service.Current.StationAi
                || !SubSystems.TryGet(out CommsSubSystem comms) || !SubSystems.TryGet(out AreaSubSystem areas)
                || !SubSystems.TryGet(out RoleSubSystem roles)) return;

            if (LeftToday <= 0d)
            {
                Log.Warning(this, "No station AI this round: today's spending cap of {cents} cents is reached", Logs.ServerOnly, _config.DayCapCents);
                return;
            }

            _channelNames.Clear();
            foreach (string id in ChannelIds)
                if (comms.TryGetChannel(id, out CommsChannel channel)) _channelNames[id] = channel.ResolveRadioHeader();

            StationAiCharacter character = StationAiCharacter.Vesper;
            StationAiSurvey survey = new(areas, roles, character.Name);
            StationAiDoors doors = new(survey.Doors);
            _core = survey.Core;
            _eyes = new StationAiEyes(survey, _core, _consent.MayHear);
            StationAiCore core = _core == null ? null : new StationAiCore(survey.RoomOf(_core.Placed), AiCore.BatterySeconds, ReadCore);
            StationAiCameras cameras = new(_eyes, survey.Rooms);
            StationAiApcs apcs = new(survey.Rooms, survey.ReadApc);
            StationAiAlarms alarms = new(survey.ReadAlarms, survey.MeasureAir, apcs.Fault);
            StationAiAir air = new(survey.Air);
            StationAiPower power = new(StationAiSurvey.PowerSupply);
            StationAiAnnouncements announcements = new(alarms, StationAiSurvey.FailingSupermatter,
                job => roles.StartingAccessOf(job).HasAll(new AccessMask(AccessLevel.Command)));
            StationAiBrief brief = new(Resources.Load<TextAsset>(BriefResource).text, survey.Rooms, survey.Doors, cameras.Rooms, core?.Room);
            _record = new StationAiRecord(SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.RoundId : 0);
            _roundStarted = Time.unscaledTimeAsDouble;
            if (_core != null) _core.ServerSetFace(AiCoreFace.Calm);
            Mind = new StationAiMind(new ChatApiModel(_config), this, brief, new StationAiWords(BlockedWords()), _config.Prices,
                character, _channelNames.Values.ToArray(), _config.Model, Math.Min(_config.CapCents / 100d, LeftToday),
                new IStationSense[] { core, alarms, apcs, air, doors, power, new StationAiMachines(survey.MachinesIn), announcements, cameras }.Where(sense => sense != null).ToArray(),
                doors, air, cameras, announcements, new StationAiCompany(_eyes), core);
            if (_core != null) _core.Resident = new StationAiResident(Mind, this, survey.Rooms, Resources.Load<TextAsset>(OddLawsResource).text);
            _record.Write($"{Mind.Character.Name} joins, on {_config.Model} at {_config.Service}, with {survey.Rooms.Count} rooms, {survey.Doors.Count} doors and cameras in {cameras.Rooms.Count} rooms; its core: {core?.Room ?? "none on this map"}");
            Log.Information(this, "Station AI {name} joins the round on {model} at {service}", Logs.ServerOnly,
                Mind.Character.Name, _config.Model, _config.Service);
        }

        /// <summary>A core that is gone from the map is as good as smashed.</summary>
        private StationAiCoreReading ReadCore()
        {
            if (_core == null || _core.IsBroken) return new StationAiCoreReading(false, 0f, 0f);
            return new StationAiCoreReading(_core.HasPower, _core.Charge, _core.TryGetComponent(out BreakableDevice casing) ? casing.Integrity / casing.MaxIntegrity : 1f);
        }

        private void EndMind()
        {
            _consent.RoundEnded();
            _toldUnheard.Clear();
            if (Mind == null) return;
            // First, so that a call still open is counted.
            Mind.Dispose();
            _record.Write("leaves. " + Mind.Describe() + " " + Mind.DescribeUsage());
            Mind = null;
            if (_core != null) _core.Resident = null;
            if (_core != null && _core.IsServerInitialized) _core.ServerSetFace(AiCoreFace.None);
            _core = null;
        }

        private IEnumerable<string> BlockedWords()
        {
            List<string> lines = new(Resources.Load<TextAsset>(WordsResource).text.Split('\n'));
            string own = Paths.GetPath(GamePaths.Config, true) + "/" + StationAiWords.FileName;
            try
            {
                if (File.Exists(own)) lines.AddRange(File.ReadAllLines(own));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Warning(this, "Can't read {file}: {error}", Logs.ServerOnly, StationAiWords.FileName, exception.Message);
            }

            return lines;
        }

        private void ReportProblem()
        {
            if (_config.Problem == _reported) return;
            _reported = _config.Problem;
            if (_reported != null) Log.Warning(this, "The station AI is on but can't run: {problem}", Logs.ServerOnly, _reported);
        }
    }
}
