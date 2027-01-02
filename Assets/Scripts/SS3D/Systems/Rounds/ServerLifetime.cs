using System;
using System.Globalization;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Comms;
using SS3D.Networking;
using UnityEngine;
namespace SS3D.Systems.Rounds
{
    public sealed partial class RoundSubSystem
    {
        private ServerLifetimeOptions _lifetime;
        private CancellationTokenSource _heartbeatCts;
        private ServerPerf _serverPerf;
        /// <summary>The last round that ran to its end, by number; a countdown that was cancelled isn't one.</summary>
        private int _finishedRound;

        private void StartServerLifetime()
        {
            _lifetime = ServerLifetimeOptions.Parse(Environment.GetCommandLineArgs());
            (_serverPerf ??= new ServerPerf(this)).Start();
            ResetServerRestart();
            if (_lifetime.ExitAfterRounds > 0)
                Log.Information(this, "Server exits after {rounds} rounds", Logs.ServerOnly, _lifetime.ExitAfterRounds);

            if (string.IsNullOrEmpty(_lifetime.HeartbeatPath))
                return;

            _heartbeatCts = new CancellationTokenSource();
            HeartbeatLoop(_lifetime.HeartbeatPath, _heartbeatCts.Token).Forget();
            Log.Information(this, "Writing heartbeat to {path}", Logs.ServerOnly, _lifetime.HeartbeatPath);
        }

        private void StopServerLifetime()
        {
            _serverPerf?.Stop();
            StopRestartCountdown();
            _heartbeatCts?.Cancel();
            _heartbeatCts?.Dispose();
            _heartbeatCts = null;
        }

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

        /// <summary>Server: a round is on, or just ended, and it is the last before <see cref="ExitIfRoundLimitReached"/> quits.</summary>
        public bool RestartsAfterThisRound => _lifetime.IsLastRound(_roundId.Value, RoundState,
            _finishedRound == _roundId.Value, _serverRestart.Value == ServerRestart.AfterRound);

        /// <summary>Warns OOC chat that this round is the last before the restart; no-op on other rounds.</summary>
        private void AnnounceRestartIfLastRound()
        {
            if (!RestartsAfterThisRound || !SubSystems.TryGet(out CommsSubSystem comms))
                return;

            Log.Information(this, ServerLifetimeOptions.RestartNotice, Logs.ServerOnly);
            comms.PostOocSystem(OocChannel.Ooc, ServerLifetimeOptions.RestartNotice);
        }

        /// <summary>After a reset: quits once the configured number of rounds has run, or if an admin asked for it.</summary>
        private void ExitIfRoundLimitReached()
        {
            if (_lifetime.ShouldExit(_roundId.Value))
                ExitForFreshProcess($"round limit {_lifetime.ExitAfterRounds} reached");
            else if (_serverRestart.Value == ServerRestart.AfterRound)
                ExitForFreshProcess("an admin asked for it after this round");
        }

        /// <summary>Tells every client the server is restarting, then quits; the supervisor starts it again.</summary>
        private void ExitForFreshProcess(string reason)
        {
            if (_exiting)
                return;

            _exiting = true;
            Log.Information(this, "Exiting for a fresh process: {reason}", Logs.ServerOnly, reason);
            StopServerLifetime();
#if !UNITY_EDITOR
            ConnectionNotices.DisconnectAll(NetworkManager, DisconnectCode.ServerRestarting);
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
