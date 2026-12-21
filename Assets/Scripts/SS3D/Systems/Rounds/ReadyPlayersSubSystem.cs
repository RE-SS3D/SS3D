#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Transporting;
using System.Collections.Generic;
using System.Linq;
using Coimbra.Services.Events;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Entities;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.PlayerControl.Events;
using SS3D.Systems.PlayerControl.Messages;
using SS3D.Systems.Rounds.Events;
using SS3D.Systems.Rounds.Messages;
using RoundStateUpdated = SS3D.Systems.Rounds.Events.RoundStateUpdated;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// Sets what players are ready or not; the ready players spawn when the round starts. Observing is not a
    /// lobby state: Observe makes a ghost at once (<see cref="EntitySubSystem.TryObserve"/>, lobby effort
    /// Decision 9), which takes the player off this list.
    /// </summary>
    public class ReadyPlayersSubSystem : NetworkSubSystem
    {
        private readonly SyncList<Player> _readyPlayers = new();

        public override void OnStartServer()
        {
            base.OnStartServer();

            ServerManager.RegisterBroadcast<ChangePlayerReadyMessage>(HandleChangePlayerReady);

            AddHandle(OnlinePlayersChanged.AddListener(HandleUserLeftServer));
            AddHandle(RoundStateUpdated.AddListener(HandleRoundStateUpdated));
        }

        public override void OnStopServer()
        {
            if (ServerManager != null)
            {
                ServerManager.UnregisterBroadcast<ChangePlayerReadyMessage>(HandleChangePlayerReady);
            }

            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();

            _readyPlayers.OnChange += HandleReadyPlayersChanged;
            SyncReadyPlayers();
        }

        private void InvokeSpawnReadyPlayers(RoundState roundState)
        {
            if (roundState != RoundState.Ongoing)
            {
                return;
            }

            // Sandbox rule: everyone connected joins, ready or not, except those already observing as ghosts.
            bool allConnected = SubSystems.TryGet(out ServerSettingsService settings) && settings.Current.AllConnectedReady;
            List<Player> spawning = (allConnected
                ? SubSystems.Get<PlayerSubSystem>().OnlinePlayers.ToList()
                : _readyPlayers.ToList()).Where(p => p != null && !InRound(p)).ToList();
            SpawnReadyPlayersEvent spawnReadyPlayersEvent = new(spawning);
            spawnReadyPlayersEvent.Invoke(this);

            _readyPlayers.Clear();
        }

        [Server]
        private void RemoveReadyPlayer(Player player, ChangeType changeType)
        {
            if (changeType == ChangeType.Addition)
            {
                return;
            }

            if (player == null)
            {
                return;
            }

            if (_readyPlayers.SingleOrDefault(match => match == player) != null)
            {
                _readyPlayers.Remove(player);
            }
        }

        /// <summary>Server: takes <paramref name="player"/> off the ready list, as when they start observing.</summary>
        [Server]
        public void Unready(Player player)
        {
            if (player != null)
            {
                _readyPlayers.Remove(player);
            }
        }

        /// <summary>Server: the player already has an entity this round, such as an observer ghost made during warmup.</summary>
        private static bool InRound(Player player) =>
            SubSystems.TryGet(out EntitySubSystem entities) && entities.IsPlayerSpawned(player);

        /// <summary>
        /// Sets the player ready state
        /// </summary>
        /// <param name="player">The player himself</param>
        /// <param name="ready">Is the player ready</param>
        [Server]
        private void SetPlayerReady(Player player, bool ready)
        {
            bool playerIsReady = _readyPlayers.Contains(player);

            switch (ready)
            {
                case true when !playerIsReady:
                    Log.Information(this, "player is {ckey} is ready", Logs.ServerOnly, player.Ckey);
                    _readyPlayers.Add(player);
                    break;
                case false when playerIsReady:
                    Log.Information(this, "player is {cCkey} is not ready", Logs.ServerOnly, player.Ckey);
                    _readyPlayers.Remove(player);
                    break;
            }
        }

        [Server]
        private void HandleChangePlayerReady(NetworkConnection sender, ChangePlayerReadyMessage m, Channel channel)
        {
            RoundState roundState = SubSystems.Get<RoundSubSystem>().CurrentRoundState;
            if (roundState is RoundState.Ongoing or RoundState.Ending)
            {
                return;
            }

            Player player = SubSystems.Get<PlayerSubSystem>().GetPlayer(sender);
            if (player == null || InRound(player))
            {
                return;
            }

            SetPlayerReady(player, m.Ready);
        }

        private void HandleReadyPlayersChanged(SyncListOperation op, int index, Player oldItem, Player newItem, bool asServer)
        {
            SyncReadyPlayers();
        }

        [Server]
        private void HandleRoundStateUpdated(ref EventContext context, in RoundStateUpdated e)
        {
            InvokeSpawnReadyPlayers(e.RoundState);
        }

        [Server]
        private void HandleUserLeftServer(ref EventContext context, in OnlinePlayersChanged e)
        {
            RemoveReadyPlayer(e.ChangedPlayer, e.ChangeType);
        }

        /// <summary>
        /// Called by manually when the ready players are changed.
        /// </summary>
        private void SyncReadyPlayers()
        {
            ReadyPlayersChanged readyPlayersChanged = new(_readyPlayers.ToList());
            readyPlayersChanged.Invoke(this);
        }

        public int Count => _readyPlayers.Count;

        /// <summary>
        /// Players who would join a round starting now: everyone online and not observing when
        /// <paramref name="allConnected"/> (<see cref="ServerSettings.AllConnectedReady"/>), else the ready list.
        /// </summary>
        [Server]
        public int EffectiveReadyCount(bool allConnected) =>
            allConnected
                ? SubSystems.Get<PlayerSubSystem>().OnlinePlayers.Count(p => p != null && !InRound(p))
                : _readyPlayers.Count;

        public bool IsReady(Player player) => player != null && _readyPlayers.Contains(player);

#if UNITY_EDITOR
        /// <summary>
        /// This method facilitates automated testing, and is not to be used in production.
        /// It simulates a ChangePlayerReadyMessage broadcast received from a client, and
        /// is handled normally by the server. Method required because the server cannot
        /// broadcast to itself.
        /// </summary>
        /// <param name="sender">The client the message is apparently from</param>
        /// <param name="m">The ChangePlayerReadyMessage apparently broadcast</param>
        [Server]
        public void ChangePlayerReadyMessageStubBroadcast(NetworkConnection sender, ChangePlayerReadyMessage m)
        {
            HandleChangePlayerReady(sender, m, Channel.Reliable);
        }
#endif
    }
}