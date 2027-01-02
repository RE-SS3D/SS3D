using System;
using System.Globalization;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Systems.Comms;
using SS3D.Networking;
using SS3D.Systems.PlayerControl;
using UnityEngine;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// Server: how long this process lives. Its heartbeat and performance lines, the exit after a number of rounds
    /// (<see cref="ServerLifetimeOptions"/>), and the restart an admin asks for when a bug outlives its round: after the
    /// round, or after a short warning (<c>admin-tools.md</c> §6). That one only where something starts the process again
    /// (<see cref="ServerLifetimeOptions.IsSupervised"/>). The round system owns it and syncs its state to clients.
    /// </summary>
    internal sealed class ServerLifetime
    {
        private readonly RoundSubSystem _round;
        private ServerLifetimeOptions _options;
        private CancellationTokenSource _heartbeatCts;
        private CancellationTokenSource _restartCts;
        private ServerPerf _serverPerf;
        /// <summary>The last round that ran to its end, by number; a countdown that was cancelled isn't one.</summary>
        private int _finishedRound;
        /// <summary>The clients were told and the process is about to quit: too late to cancel.</summary>
        private bool _exiting;

        public ServerLifetime(RoundSubSystem round) => _round = round;

        /// <summary>A round is on, or just ended, and it is the last before <see cref="ExitIfDue"/> quits.</summary>
        public bool EndsAfterThisRound => IsLast(_round.PlannedRestart == ServerRestart.AfterRound);

        /// <summary>The same by the round limit alone, which no admin can call off.</summary>
        public bool ReachesLimitThisRound => IsLast(restartPlanned: false);

        public void Start()
        {
            _options = ServerLifetimeOptions.Parse(Environment.GetCommandLineArgs());
            (_serverPerf ??= new ServerPerf(_round)).Start();
            _exiting = false;
            _round.SyncRestart(_options.IsSupervised, ServerRestart.None);
            if (_options.ExitAfterRounds > 0)
                Log.Information(_round, "Server exits after {rounds} rounds", Logs.ServerOnly, _options.ExitAfterRounds);

            if (string.IsNullOrEmpty(_options.HeartbeatPath))
                return;

            _heartbeatCts = new CancellationTokenSource();
            HeartbeatLoop(_options.HeartbeatPath, _heartbeatCts.Token).Forget();
            Log.Information(_round, "Writing heartbeat to {path}", Logs.ServerOnly, _options.HeartbeatPath);
        }

        public void Stop()
        {
            _serverPerf?.Stop();
            StopRestartCountdown();
            _heartbeatCts?.Cancel();
            _heartbeatCts?.Dispose();
            _heartbeatCts = null;
        }

        private bool IsLast(bool restartPlanned) =>
            _options.IsLastRound(_round.RoundId, _round.CurrentRoundState, _finishedRound == _round.RoundId, restartPlanned);

        /// <summary>Runs on the main thread (PlayerLoop), so a stalled frame stops the heartbeat.</summary>
        private static async UniTaskVoid HeartbeatLoop(string path, CancellationToken cancellationToken)
        {
            TimeSpan interval = TimeSpan.FromSeconds(ServerLifetimeOptions.HeartbeatSeconds);
            bool warned = false;
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    File.WriteAllText(path, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    if (!warned)
                        Debug.LogWarning($"[Rounds] Could not write heartbeat {path}: {exception.Message}");
                    warned = true;
                }

                if (await UniTask.Delay(interval, ignoreTimeScale: true, cancellationToken: cancellationToken).SuppressCancellationThrow())
                    return;
            }
        }

        public void NoteRoundFinished() => _finishedRound = _round.RoundId;

        /// <summary>The start was cancelled or failed, so there is no round to restart after: the plan goes with it.</summary>
        public void DropPlanWithRound()
        {
            if (_round.PlannedRestart != ServerRestart.AfterRound)
                return;

            _round.SyncRestart(_options.IsSupervised, ServerRestart.None);
            RoundEndSupport.NoticeAdmins(_round, "The round didn't start, so the server restart after it was dropped.");
            PostRestartNotice("The server restart was cancelled.");
            TellVotedMapIsBack();
        }

        /// <summary>Warns OOC chat that this round is the last before the restart; no-op on other rounds.</summary>
        public void AnnounceIfLastRound()
        {
            if (!EndsAfterThisRound || !SubSystems.TryGet(out CommsSubSystem comms))
                return;

            Log.Information(_round, ServerLifetimeOptions.RestartNotice, Logs.ServerOnly);
            comms.PostOocSystem(OocChannel.Ooc, ServerLifetimeOptions.RestartNotice);
        }

        /// <summary>After a reset: quits once the configured number of rounds has run, or if an admin asked for it.</summary>
        public void ExitIfDue()
        {
            if (_options.ShouldExit(_round.RoundId))
                ExitForFreshProcess($"round limit {_options.ExitAfterRounds} reached");
            else if (_round.PlannedRestart == ServerRestart.AfterRound)
                ExitForFreshProcess("an admin asked for it after this round");
        }

        /// <summary>An admin's request; false when it doesn't apply (<see cref="ServerRestartRules"/>) or nothing would start the server again.</summary>
        public bool TryApplyRestart(RoundAdminAction action, NetworkConnection sender)
        {
            if (!_options.IsSupervised || _exiting
                || !ServerRestartRules.TryApply(action, _round.PlannedRestart, _round.CurrentRoundState, out ServerRestart next))
                return false;

            string ckey = SubSystems.Get<PlayerSubSystem>().GetCkey(sender);
            StopRestartCountdown();
            _round.SyncRestart(true, next);
            switch (next)
            {
                case ServerRestart.AfterRound:
                    RoundEndSupport.NoticeAdmins(_round, $"{ckey} is restarting the server after this round.");
                    AnnounceIfLastRound();
                    TellVotedMapIsLost();
                    break;
                case ServerRestart.Now:
                    RoundEndSupport.NoticeAdmins(_round, $"{ckey} is restarting the server now.");
                    Warn($"The server restarts in {ServerRestartRules.WarningSeconds} seconds.");
                    TellVotedMapIsLost();
                    _restartCts = CancellationTokenSource.CreateLinkedTokenSource(_round.destroyCancellationToken);
                    RestartAfterWarning(_restartCts.Token).Forget();
                    break;
                default:
                    RoundEndSupport.NoticeAdmins(_round, $"{ckey} cancelled the server restart.");
                    Warn("The server restart was cancelled.");
                    AnnounceIfLastRound(); // The round limit can still make this round the last.
                    TellVotedMapIsBack();
                    break;
            }

            return true;
        }

        private static void PostRestartNotice(string notice)
        {
            if (SubSystems.TryGet(out CommsSubSystem comms))
                comms.PostOocSystem(OocChannel.Ooc, notice);
        }

        /// <summary>On everyone's screen as well as in chat, like the round-end warnings: a chat line alone is missed in a fight.</summary>
        private static void Warn(string notice)
        {
            PostRestartNotice(notice);
            if (SubSystems.TryGet(out CommsSubSystem comms))
                comms.SendAnnouncement(notice);
        }

        /// <summary>The map setting doesn't outlive the process (round-config.md §7a), and players were told their pick was next.</summary>
        private void TellVotedMapIsLost()
        {
            if (TryGetWaitingPick(out string map))
                PostRestartNotice($"The map you voted for, {map}, won't be next: the server starts again on its own map.");
        }

        private void TellVotedMapIsBack()
        {
            if (!EndsAfterThisRound && TryGetWaitingPick(out string map))
                PostRestartNotice($"The map you voted for, {map}, is next after all.");
        }

        /// <summary>The voted map that a later round would play; not the one this round is loading.</summary>
        private bool TryGetWaitingPick(out string title)
        {
            string pick = SubSystems.TryGet(out ServerSettingsService settings) ? settings.VotedPick : null;
            bool waits = pick != null && !(_round.CurrentRoundState == RoundState.Preparing && pick == _round.StationName);
            title = waits ? StationMaps.Title(pick) : null;
            return waits;
        }

        private void StopRestartCountdown()
        {
            _restartCts?.Cancel();
            _restartCts?.Dispose();
            _restartCts = null;
        }

        /// <summary>Skips the round's own end on purpose: it may be what is broken.</summary>
        private async UniTaskVoid RestartAfterWarning(CancellationToken cancellationToken)
        {
            TimeSpan warning = TimeSpan.FromSeconds(ServerRestartRules.WarningSeconds);
            if (await UniTask.Delay(warning, ignoreTimeScale: true, cancellationToken: cancellationToken).SuppressCancellationThrow())
                return;

            try
            {
                if (SubSystems.TryGet(out MapEditorStopFlow stopFlow))
                    stopFlow.HandleUnsavedMapEditsBeforeUnload();
            }
            catch (Exception exception)
            {
                Log.Error(_round, exception, "Keeping map edits before the restart failed: {error}", Logs.ServerOnly, exception.Message);
            }

            ExitForFreshProcess("an admin asked for it now");
        }

        /// <summary>Tells every client the server is restarting, then quits; the supervisor starts it again.</summary>
        private void ExitForFreshProcess(string reason)
        {
            if (_exiting)
                return;

            _exiting = true;
            Log.Information(_round, "Exiting for a fresh process: {reason}", Logs.ServerOnly, reason);
            Stop();
#if !UNITY_EDITOR
            ConnectionNotices.DisconnectAll(_round.NetworkManager, DisconnectCode.ServerRestarting);
            QuitOnceClientsAreTold().Forget();
#endif
        }

        /// <summary>The notice goes out on a later tick; quitting in this frame would drop the reason.</summary>
        private static async UniTaskVoid QuitOnceClientsAreTold()
        {
            await UniTask.Delay(TimeSpan.FromSeconds(ConnectionNotices.GraceSeconds), ignoreTimeScale: true);
            UnityEngine.Application.Quit(0);
        }
    }
}
