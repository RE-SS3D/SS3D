using System;
using System.Globalization;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using FishNet.Object;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Comms;
using SS3D.Networking;
using UnityEngine;
#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
namespace SS3D.Systems.Rounds
{
    public sealed partial class RoundSubSystem
    {
        private ServerLifetimeOptions _lifetime;
        private CancellationTokenSource _heartbeatCts;
        private ServerPerf _serverPerf;

        [Server]
        private void StartServerLifetime()
        {
            _lifetime = ServerLifetimeOptions.Parse(Environment.GetCommandLineArgs());
            (_serverPerf ??= new ServerPerf(this)).Start();
            if (_lifetime.ExitAfterRounds > 0)
                Log.Information(this, "Server exits after {rounds} rounds", Logs.ServerOnly, _lifetime.ExitAfterRounds);

            if (string.IsNullOrEmpty(_lifetime.HeartbeatPath))
                return;

            _heartbeatCts = new CancellationTokenSource();
            HeartbeatLoop(_lifetime.HeartbeatPath, _heartbeatCts.Token).Forget();
            Log.Information(this, "Writing heartbeat to {path}", Logs.ServerOnly, _lifetime.HeartbeatPath);
        }

        [Server]
        private void StopServerLifetime()
        {
            _serverPerf?.Stop();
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

        /// <summary>Server: the current round is the last before <see cref="ExitIfRoundLimitReached"/> quits.</summary>
        private bool RestartsAfterThisRound => _lifetime.ShouldExit(_roundId.Value);

        /// <summary>Warns OOC chat that this round is the last before the restart; no-op on other rounds.</summary>
        [Server]
        private void AnnounceRestartIfLastRound()
        {
            if (!RestartsAfterThisRound || !SubSystems.TryGet(out CommsSubSystem comms))
                return;

            Log.Information(this, ServerLifetimeOptions.RestartNotice, Logs.ServerOnly);
            comms.PostOocSystem(OocChannel.Ooc, ServerLifetimeOptions.RestartNotice);
        }

        /// <summary>After a reset: quits once the configured number of rounds has run.</summary>
        [Server]
        private void ExitIfRoundLimitReached()
        {
            if (!_lifetime.ShouldExit(_roundId.Value))
                return;

            Log.Information(this, "Round limit {rounds} reached; exiting for a fresh process", Logs.ServerOnly, _lifetime.ExitAfterRounds);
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
