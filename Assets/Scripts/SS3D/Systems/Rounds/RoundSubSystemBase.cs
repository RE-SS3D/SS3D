#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using FishNet.CodeGenerating;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Permissions;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Rounds.Events;
using SS3D.Systems.Rounds.Messages;
using RoundStateUpdated = SS3D.Systems.Rounds.Events.RoundStateUpdated;
using RoundTickUpdated = SS3D.Systems.Rounds.Events.RoundTickUpdated;

#pragma warning disable CS1998

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// Base for the round system, done here to avoid too much code in the round system
    /// </summary>
    public class RoundSubSystemBase : NetworkSubSystem
    {
        /// <summary>
        /// The current round state.
        /// </summary>
        [Header("Round Information")]
        [AllowMutableSyncType] [SerializeField] private SyncVar<RoundState> _roundState = new();

        // Client: whether this session has delivered a round state yet (the first is the join's, not a transition).
        private bool _clientSawRoundState;

        /// <summary>
        /// How much time has passed.
        /// </summary>
        [AllowMutableSyncType] [SerializeField] private SyncVar<int> _currentTimerSeconds = new();

        /// <summary>
        /// How many seconds of warmup.
        /// </summary>
        [Header("Warmup")]
        [AllowMutableSyncType] [SerializeField]
        protected SyncVar<int> _warmupSeconds = new(5);

        /// <summary>
        /// The cancellation token for the round system, it cancels the tick count.
        /// </summary>
        protected CancellationTokenSource TickCancellationToken;

        /// <summary>
        /// Cancels the in-flight round operation when a newer start/stop request arrives.
        /// </summary>
        private CancellationTokenSource _roundOperationCts;

        private int _roundOperationGeneration;

        protected override void OnAwake()
        {
            base.OnAwake();
            _roundState.OnChange += SyncRoundState;
            _currentTimerSeconds.OnChange += SyncCurrentTimerSeconds;
        }

        /// <summary>
        /// The current round state.
        /// </summary>
        protected RoundState RoundState
        {
            get => _roundState.Value;
            set => _roundState.Value = value;
        }

        /// <summary>
        /// The current round elapsed seconds.
        /// </summary>
        protected int RoundSeconds
        {
            get => _currentTimerSeconds.Value;
            set => _currentTimerSeconds.Value = value;
        }

        /// <summary>
        /// Shortcut to see if the round is warming up.
        /// </summary>
        protected bool IsWarmingUp => RoundState == RoundState.WarmingUp;

        /// <summary>
        /// Shortcut to see if the round is ongoing.
        /// </summary>
        protected bool IsOngoing => RoundState == RoundState.Ongoing;

        /// <summary>
        /// Authoritative round state replicated to clients.
        /// </summary>
        public RoundState CurrentRoundState => _roundState.Value;

        public int CurrentTimerSeconds => _currentTimerSeconds.Value;

        public override void OnStartServer()
        {
            base.OnStartServer();

            ServerSubscribeToEvents();
        }

        public override void OnStopServer()
        {
            Interlocked.Increment(ref _roundOperationGeneration);
            TickCancellationToken?.Cancel();
            TickCancellationToken?.Dispose();
            TickCancellationToken = null;
            _roundOperationCts?.Cancel();
            _roundOperationCts?.Dispose();
            _roundOperationCts = null;
            ServerManager.UnregisterBroadcast<ChangeRoundStateMessage>(HandleRequestStartRound);
            base.OnStopServer();
        }

        /// <summary>
        /// Runs on the server to listen to events
        /// </summary>
        [Server]
        private void ServerSubscribeToEvents()
        {
            ServerManager.RegisterBroadcast<ChangeRoundStateMessage>(HandleRequestStartRound);
        }

        [Server]
        private void HandleRequestStartRound(NetworkConnection conn, ChangeRoundStateMessage m, FishNet.Transporting.Channel channel)
        {
            AuthorizeChangeRoundState(conn, m);
        }

        /// <summary>
        /// Process the start round request.
        /// </summary>
        /// <param name="conn">The connection that requested the round start.</param>
        /// <param name="m"></param>
        [Server]
        private void AuthorizeChangeRoundState(NetworkConnection conn, ChangeRoundStateMessage m)
        {
            const ServerRoleTypes requiredRole = ServerRoleTypes.Administrator;

            PlayerSubSystem playerSystem = SubSystems.Get<PlayerSubSystem>();
            PermissionSubSystem permissionSystem = SubSystems.Get<PermissionSubSystem>();

            // Gets the player that matches the connection, uses the ckey as the user id
            string userCkey = playerSystem.GetCkey(conn);

            // Checks if player can call a round start
            if (!permissionSystem.IsAtLeast(userCkey, requiredRole))
            {
                Log.Information(this, "User {ckey} doesn't have {requiredRole} permission", Logs.ServerOnly, userCkey, requiredRole);
            }
            else
            {
                Log.Information(this, "User {ckey} has started the round", Logs.ServerOnly, userCkey);
                if (m.State) RequestRoundStateChange(m);
                else RequestPlayerRoundStop(conn);
            }
        }

        /// <summary>A player-requested stop; the subclass may ask that player to confirm first.</summary>
        [Server]
        protected virtual void RequestPlayerRoundStop(NetworkConnection sender) =>
            RequestRoundStateChange(new ChangeRoundStateMessage(false));

        /// <summary>
        /// Single-flight entry point for round transitions. Supersedes any in-flight operation.
        /// </summary>
        [Server]
        protected void RequestRoundStateChange(ChangeRoundStateMessage m)
        {
            switch (RoundRequestRules.Evaluate(RoundState, m.State))
            {
                case RoundRequestOutcome.CancelCountdown:
                    CancelCountdown();
                    break;
                case RoundRequestOutcome.Run:
                    RunRoundStateChangeAsync(m).Forget();
                    break;
            }
        }

        [Server]
        private async UniTaskVoid RunRoundStateChangeAsync(ChangeRoundStateMessage m)
        {
            int generation = Interlocked.Increment(ref _roundOperationGeneration);
            CancelTick();
            _roundOperationCts?.Cancel();
            _roundOperationCts?.Dispose();
            _roundOperationCts = new CancellationTokenSource();
            CancellationToken cancellationToken = _roundOperationCts.Token;

            try
            {
                await ProcessChangeRoundState(m, cancellationToken);
            }
            catch (OperationCanceledException) when (generation != Volatile.Read(ref _roundOperationGeneration))
            {
                // Superseded by a newer round operation.
            }
        }

        [Server]
        protected virtual void CancelCountdown()
        {
            Interlocked.Increment(ref _roundOperationGeneration);
            _roundOperationCts?.Cancel();
            CancelTick();
            RoundState = RoundState.Stopped;
            RoundSeconds = 0;
        }

        [Server]
        protected void CancelTick()
        {
            TickCancellationToken?.Cancel();
            TickCancellationToken?.Dispose();
            TickCancellationToken = null;
        }

        [Server]
        protected virtual async UniTask ProcessChangeRoundState(ChangeRoundStateMessage changeRoundStateMessage, CancellationToken cancellationToken)
        {
            throw new NotImplementedException("Method is not implemented, please do, you moron 😘");
        }

        [Server]
        protected virtual async UniTask ProcessEndRound(CancellationToken cancellationToken)
        {
            throw new NotImplementedException("Method is not implemented, please do, you moron 😘");
        }

        [Server]
        protected virtual async UniTask ProcessRoundTick(CancellationToken cancellationToken)
        {
            throw new NotImplementedException("Method is not implemented, please do, you moron 😘");
        }

        [Server]
        protected virtual async UniTask PrepareRound(CancellationToken cancellationToken)
        {
            throw new NotImplementedException("Method is not implemented, please do, you moron 😘");
        }

        [Server]
        protected virtual async UniTask StopRound(CancellationToken cancellationToken)
        {
            throw new NotImplementedException("Method is not implemented, please do, you moron 😘");
        }

        /// <summary>
        /// Called by fishnet to update the timer.
        /// </summary>
        private void SyncCurrentTimerSeconds(int oldValue, int newValue, bool asServer)
        {
            if (!asServer && IsHostInitialized)
            {
                return;
            }

            RoundTickUpdated roundTickUpdated = new(newValue);
            roundTickUpdated.Invoke(this);
        }

        /// <summary>
        /// Called by fishnet to update the round state.
        /// </summary>
        private void SyncRoundState(RoundState oldValue, RoundState newValue, bool asServer)
        {
            if (!asServer && IsHostInitialized)
            {
                return;
            }

            if (newValue == RoundState.Stopped)
            {
                RoundMarks.ClearLocal();
                if (asServer && SubSystems.TryGet(out Liquids.FloorLiquidSubSystem liquids))
                {
                    Health.GibPools.Clear();
                    liquids.ServerClear();
                }
            }

            // A pure client's round reset (E-8): on Preparing, before the next round spawns anything. Not on Stopped: the
            // server's despawns arrive after it, so the round's objects still exist. Not on the first state this client sees:
            // joining during Preparing brings the new round's spawns in the same batch, and the session's begin already reset
            // everything a round could have left. The server resets itself in the round loop; a host's client half is skipped above.
            if (!asServer)
            {
                if (_clientSawRoundState && newValue == RoundState.Preparing)
                {
                    SessionScope.EndRound();
                }

                _clientSawRoundState = true;
            }

            Log.Information(this, _roundState.Value.ToString(), Logs.ServerOnly);

            RoundStateUpdated roundStateUpdated = new(newValue);
            roundStateUpdated.Invoke(this);
        }
    }
}
