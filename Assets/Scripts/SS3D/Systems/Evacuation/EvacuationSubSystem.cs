using System;
using System.Collections.Generic;
using Coimbra.Services.Events;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Area;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Data.Persistence;
using SS3D.Systems.Persistence;
using SS3D.Systems.Rounds;
using SS3D.Systems.Rounds.Events;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using UnityEngine;

namespace SS3D.Systems.Evacuation
{
    /// <summary>
    /// The evacuation (<c>round-end.md</c> §3): takes calls and recalls, keeps the countdowns, flies the shuttle, locks the
    /// escape roster at departure and ends the round on arrival. Clients read the phase and the countdown here.
    /// </summary>
    public sealed class EvacuationSubSystem : NetworkSubSystem
    {
        [SerializeField] private ShuttleGrid _shuttlePrefab;

        private readonly SyncVar<EvacPhase> _phase = new();

        /// <summary>Whole seconds, sent once a second while something counts down: an admin can pause the clock or skip ahead.</summary>
        private readonly SyncVar<int> _secondsLeft = new();
        private readonly SyncVar<bool> _recallLocked = new();
        private readonly SyncVar<string> _dockName = new(string.Empty);

        private readonly EvacStateMachine _machine = new();
        private readonly EscapeRoster _roster = new();
        private readonly EvacConsoleWatch _consoles = new();

        private EvacShuttle _shuttle;
        private Coroutine _building;
        private PersistenceSubSystem _persistence;
        private TileGroup _template;
        private bool _templateRead;

        public EvacPhase Phase => _phase.Value;

        /// <summary>Until the next phase, in whole seconds.</summary>
        public int SecondsLeft => _secondsLeft.Value;

        public bool RecallLocked => _recallLocked.Value;

        /// <summary>The room behind the dock; empty on a map without names there, and before the first call.</summary>
        public string DockName => _dockName.Value;

        /// <summary>The shuttle has left: nobody joins the round any more.</summary>
        public bool HasDeparted => Phase is EvacPhase.InTransit or EvacPhase.Arrived;

        /// <summary>Server: the shuttle's grid, while there is one.</summary>
        public ShuttleGrid ServerGrid => _shuttle?.Grid;

        /// <summary>Server: the crew can walk aboard.</summary>
        public bool ServerAtDock => _shuttle is { AtDock: true };

        /// <summary>Server: whether <paramref name="ckey"/> was alive and aboard when the shuttle left.</summary>
        public bool ServerIsPassenger(string ckey) => _roster.Contains(ckey);

        public override void OnStartServer()
        {
            base.OnStartServer();
            TimeManager.OnTick += ServerTick;
            AddHandle(RoundTickUpdated.AddListener(HandleRoundTick));
            AddHandle(RoundStateUpdated.AddListener(HandleRoundStateUpdated));
            SubSystems.WhenRegistered<PersistenceSubSystem>(this, WatchMapLoads);
        }

        public override void OnStopServer()
        {
            TimeManager.OnTick -= ServerTick;
            if (_persistence != null)
                _persistence.OnBeforeRestore -= HandleBeforeRestore;
            _persistence = null;
            ServerReset();
            base.OnStopServer();
        }

        /// <summary>Server: why a call would be refused now; <paramref name="early"/> takes one in a round's first minutes too.</summary>
        public EvacRefusal ServerCallRefusal(bool early = false)
        {
            if (this.RefuseOnClient()) return EvacRefusal.NoRound;
            return TryGetRound(out RoundSubSystem rounds)
                ? Explained(_machine.CallRefusal(RoundAge(rounds, early), TryGetDock(out _)))
                : EvacRefusal.NoRound;
        }

        public EvacRefusal ServerRecallRefusal()
        {
            if (this.RefuseOnClient()) return EvacRefusal.NoRound;
            return TryGetRound(out _) ? _machine.RecallRefusal() : EvacRefusal.NoRound;
        }

        /// <summary>Server: calls the shuttle. The caller has checked who asks.</summary>
        public EvacRefusal ServerCall(bool early = false)
        {
            if (this.RefuseOnClient()) return EvacRefusal.NoRound;
            if (!TryGetRound(out RoundSubSystem rounds))
                return EvacRefusal.NoRound;

            bool hasDock = TryGetDock(out TileEdge dock);
            EvacRefusal refusal = Explained(_machine.Call(RoundAge(rounds, early), hasDock));
            if (refusal != EvacRefusal.None)
                return refusal;

            SendShuttle(dock);
            Announce(EvacText.Called(_machine.SecondsLeft), CommsAudioTrackIds.ShuttleCalled);
            Publish();
            return EvacRefusal.None;
        }

        public EvacRefusal ServerRecall()
        {
            if (this.RefuseOnClient()) return EvacRefusal.NoRound;
            if (!TryGetRound(out _))
                return EvacRefusal.NoRound;

            EvacRefusal refusal = _machine.Recall();
            if (refusal != EvacRefusal.None)
                return refusal;

            Announce(EvacText.Recalled, CommsAudioTrackIds.ShuttleRecalled);
            Publish();
            return EvacRefusal.None;
        }

        /// <summary>Server, an admin's: cuts <paramref name="phase"/>'s countdown short, so the shuttle docks or leaves now.</summary>
        public bool ServerSkip(EvacPhase phase)
        {
            if (this.RefuseOnClient()) return false;
            if (!TryGetRound(out _) || !_machine.Skip(phase))
                return false;

            Publish();
            return true;
        }

        private static float RoundAge(RoundSubSystem rounds, bool early) =>
            early ? Mathf.Max(EvacTimes.EarliestCall, rounds.CurrentTimerSeconds) : rounds.CurrentTimerSeconds;

        private static bool TryGetRound(out RoundSubSystem rounds) =>
            SubSystems.TryGet(out rounds) && rounds.CurrentRoundState == RoundState.Ongoing;

        private void ServerTick()
        {
            if (_machine.Phase == EvacPhase.Idle || !SubSystems.TryGet(out RoundSubSystem rounds) || rounds.Holds.ClockHeld)
                return;

            float seconds = (float)TimeManager.TickDelta;
            if (rounds.CurrentRoundState == RoundState.Ongoing && _machine.Tick(seconds))
                HandlePhaseStarted(rounds);

            Fly(seconds);
            Publish();
        }

        private void SoundEngines(EvacEngineCue cue)
        {
            if (this.RefuseOnClient()) return;
            if (cue == EvacEngineCue.None || Template is not { } template)
                return;

            // The grid is still drawn where it was before this tick.
            Vector3 engines = EvacEngineAudio.EnginesOf(template);
            RpcSoundEngines(cue, _shuttle.Grid, engines, _shuttle.Grid.Shown.PointToWorld(engines));
        }

        [ObserversRpc]
        private void RpcSoundEngines(EvacEngineCue cue, ShuttleGrid grid, Vector3 engines, Vector3 from) =>
            EvacEngineAudio.Play(cue, grid, engines, from);

        /// <summary>It flies on while the round is ending, though nothing counts down any more.</summary>
        private void Fly(float seconds)
        {
            if (_shuttle == null || _shuttle.Grid == null)
                return;

            ShuttleDriveState before = _shuttle.Drive.State;
            switch (_machine.Phase)
            {
                case EvacPhase.Called:
                    _shuttle.FlyIn(_machine.SecondsLeft, seconds);
                    break;
                case EvacPhase.Docked:
                    _shuttle.Hold(seconds);
                    break;
                case EvacPhase.InTransit:
                case EvacPhase.Arrived:
                    _shuttle.Leave(_machine.SecondsLeft, seconds);
                    break;
                case EvacPhase.Returning:
                    _shuttle.Leave(float.PositiveInfinity, seconds);
                    break;
            }

            SoundEngines(EvacEngineAudio.Due(before, _shuttle.Drive.State));
        }

        private void HandlePhaseStarted(RoundSubSystem rounds)
        {
            switch (_machine.Phase)
            {
                case EvacPhase.Docked:
                    Announce(EvacText.Docked(_dockName.Value, _machine.SecondsLeft), CommsAudioTrackIds.ShuttleDocked);
                    break;
                case EvacPhase.InTransit:
                    rounds.Holds.ArrivalsClosed = true;
                    SubSystems.GetOrNull<EntitySubSystem>()?.ServerWithdrawRespawns();
                    _shuttle?.ShutHatch();
                    _roster.Lock(CollectPassengers());
                    Announce(EvacText.Departed);
                    break;
                case EvacPhase.Arrived:
                    rounds.RequestRoundEnd(RoundEndRequest.Evacuated(new Arrival(_roster.Resolve(CollectPassengers()), _shuttle)));
                    break;
                case EvacPhase.Idle:
                    RemoveShuttle();
                    break;
            }
        }

        private void HandleRoundTick(ref EventContext context, in RoundTickUpdated e)
        {
            WatchConsoles();
            WatchCrew();
        }

        private void WatchMapLoads(PersistenceSubSystem persistence)
        {
            if (!IsServerStarted || _persistence == persistence)
                return;

            _persistence = persistence;
            _persistence.OnBeforeRestore += HandleBeforeRestore;
        }

        /// <summary>A map loaded mid-round takes the old one's consoles away, and a small one is there before the next round tick.</summary>
        private void HandleBeforeRestore(PersistenceLayer layer)
        {
            if (layer == PersistenceLayer.StationTemplate)
                _consoles.Reset();
        }

        /// <summary>The last console is gone: nobody can call the shuttle any more, so it is called (/tg/ <c>autoEvac</c>).</summary>
        private void WatchConsoles()
        {
            if (!TryGetRound(out _))
                return;

            // A longer load is still at it: the old map's consoles may yet stand (HandleBeforeRestore).
            if (_persistence != null && _persistence.IsRestoringStationTemplate)
            {
                _consoles.Reset();
                return;
            }

            int standing = 0;
            foreach (IEvacConsole console in SceneRegistry<IEvacConsole>.All)
                standing += console.IsOnStation ? 1 : 0;

            if (!_consoles.IsDue(standing, _machine.Phase) || !_machine.CallWithoutConsole(TryGetDock(out TileEdge dock)))
                return;

            SendShuttle(dock);
            Announce(EvacText.CalledWithoutConsole(_machine.SecondsLeft), CommsAudioTrackIds.ShuttleCalled);
            Publish();
        }

        private void WatchCrew()
        {
            if (_machine.RecallLocked || _machine.Phase is not (EvacPhase.Idle or EvacPhase.Called) || !TryGetRound(out _)
                || !SubSystems.TryGet(out ServerSettingsService settings))
            {
                return;
            }

            int percent = settings.Current.AutoEvacuationPercent;
            if (percent <= 0)
                return;

            Dictionary<string, bool> crew = new(StringComparer.Ordinal);
            foreach (RoundOutcomePlayer player in RoundEndSupport.CollectRoster())
            {
                if (!player.Antagonist)
                    crew[player.Ckey] = player.Alive;
            }

            int living = 0;
            foreach (bool alive in crew.Values)
                living += alive ? 1 : 0;

            bool underWay = _machine.Phase == EvacPhase.Called;
            if (!EvacAutoCallRule.IsDue(crew.Count, living, percent) || !_machine.CallAutomatically(TryGetDock(out TileEdge dock)))
                return;

            if (!underWay)
                SendShuttle(dock);
            Announce(EvacText.CalledAutomatically(_machine.SecondsLeft), CommsAudioTrackIds.ShuttleCalled);
            Publish();
        }

        private void HandleRoundStateUpdated(ref EventContext context, in RoundStateUpdated e)
        {
            if (e.RoundState is RoundState.Stopped or RoundState.Preparing)
                ServerReset();
        }

        private void ServerReset()
        {
            if (this.RefuseOnClient()) return;
            _machine.Reset();
            _roster.Clear();
            _consoles.Reset();
            _templateRead = false;
            _template = null;
            RemoveShuttle();
            Publish();
        }

        /// <summary>A missing shuttle isn't the map's fault, so it isn't told as a missing dock.</summary>
        private EvacRefusal Explained(EvacRefusal refusal) =>
            refusal == EvacRefusal.NoDock && Template == null ? EvacRefusal.NoShuttle : refusal;

        /// <summary>The first evac dock on the map; false without one, or without a shuttle to send.</summary>
        private bool TryGetDock(out TileEdge dock)
        {
            dock = default;
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.SpawnPoints == null || Template == null)
                return false;

            foreach (SpawnPointRecord spawn in tiles.SpawnPoints.Records)
            {
                if (spawn.Kind == SpawnPointKind.EvacDock)
                {
                    dock = new TileEdge(TileCoord.At(spawn.Position, TileMapRegistry.StationId), spawn.Direction);
                    return true;
                }
            }

            return false;
        }

        private TileGroup Template
        {
            get
            {
                if (_templateRead)
                    return _template;

                _templateRead = true;
                _template = TileGroupStore.Load(EvacShuttleBuilder.Template);
                if (_template == null || _shuttlePrefab == null)
                {
                    _template = null;
                    Log.Error(this, "No emergency shuttle: the template {template} or the shuttle's prefab is missing", Logs.ServerOnly,
                        EvacShuttleBuilder.Template);
                }

                return _template;
            }
        }

        private void SendShuttle(TileEdge dock)
        {
            if (this.RefuseOnClient()) return;
            RemoveShuttle();
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            TileGroup template = Template;
            _dockName.Value = NameOf(dock);

            // The pose doesn't depend on which map the hatch is on, which the grid only has once it is spawned.
            GridFrame place = DockFit.Pose(new TileEdge(new TileCoord(TileMapRegistry.StationId, template.dock.cell), template.dock.outward), dock);
            Vector2Int outward = TileHelper.CoordinateDifferenceInFrontFacingDirection(dock.Outward);
            Vector3 far = place.Position + (new Vector3(outward.x, 0f, outward.y) * EvacShuttleRoute.FarDistance);
            ShuttleGrid grid = Instantiate(_shuttlePrefab, far, Quaternion.Euler(0f, place.Yaw, 0f));
            ServerManager.Spawn(grid.gameObject);
            if (!tiles.TryGetMap(grid.Id, out TileMap map))
            {
                Log.Error(this, "The emergency shuttle has no map to be built on", Logs.ServerOnly);
                return;
            }

            TileEdge hatch = new(new TileCoord(grid.Id, template.dock.cell), template.dock.outward);
            _shuttle = new EvacShuttle(new EvacShuttleParts(tiles, grid, map, hatch, dock));
            _shuttle.Drive.ServerSetNose(EvacEngineAudio.NoseOf(template));
            _shuttle.Drive.ServerSet(ShuttleDriveState.Hyperspace);
            _building = StartCoroutine(BuildShuttle(tiles, map, template, _shuttle));
        }

        private System.Collections.IEnumerator BuildShuttle(TileSubSystem tiles, TileMap map, TileGroup template, EvacShuttle shuttle)
        {
            yield return EvacShuttleBuilder.Build(tiles, map, template);
            shuttle.Built = true;
            _building = null;
        }

        private void RemoveShuttle()
        {
            if (this.RefuseOnClient()) return;
            if (_building != null)
            {
                StopCoroutine(_building);
                _building = null;
            }

            _shuttle?.Remove();
            _shuttle = null;
        }

        private static string NameOf(TileEdge dock)
        {
            if (!SubSystems.TryGet(out AreaSubSystem areas))
                return string.Empty;

            TileCoord inside = dock.Tile.Offset(-TileHelper.CoordinateDifferenceInFrontFacingDirection(dock.Outward));
            return areas.TryGetAreaForTile(dock.Tile, out AreaRecord area) || areas.TryGetAreaForTile(inside, out area)
                ? area.DisplayName : string.Empty;
        }

        /// <summary>Everyone who took a body, by where their current one is.</summary>
        private List<EvacPassenger> CollectPassengers()
        {
            HashSet<string> aboard = new(StringComparer.Ordinal);
            if (SubSystems.TryGet(out EntitySubSystem entities) && _shuttle != null)
            {
                foreach (Entity entity in entities.SpawnedPlayers)
                {
                    if (entity is Human && entity.Ckey is { } ckey && _shuttle.IsAboard(entity))
                        aboard.Add(ckey);
                }
            }

            List<EvacPassenger> everyone = new();
            foreach (RoundOutcomePlayer player in RoundEndSupport.CollectRoster())
                everyone.Add(new EvacPassenger(player.Ckey, player.Alive, aboard.Contains(player.Ckey)));
            return everyone;
        }

        /// <summary>Tells the station; <paramref name="soundId"/> is the announcer's voice for it. /tg/ has none for the departure.</summary>
        private static void Announce(string text, string soundId = null)
        {
            if (SubSystems.TryGet(out CommsSubSystem comms))
                comms.SendAnnouncement(text, soundId, isSoundSpeech: true);
        }

        private void Publish()
        {
            if (this.RefuseOnClient()) return;
            if (SubSystems.TryGet(out RoundSubSystem rounds))
                rounds.Holds.TimeLimitHeld = _machine.HoldsRoundTimer;

            if (_machine.Phase == EvacPhase.Idle)
                _dockName.Value = string.Empty;
            _phase.Value = _machine.Phase;
            _secondsLeft.Value = Mathf.CeilToInt(_machine.SecondsLeft);
            _recallLocked.Value = _machine.RecallLocked;
        }

        private sealed class Arrival : IEvacuationResult
        {
            private readonly EvacShuttle _shuttle;

            public Arrival(IReadOnlyDictionary<string, EscapeFate> fates, EvacShuttle shuttle)
            {
                Fates = fates;
                _shuttle = shuttle;
            }

            public IReadOnlyDictionary<string, EscapeFate> Fates { get; }

            public bool IsAboard(Component thing) => _shuttle != null && _shuttle.IsAboard(thing);
        }
    }
}
