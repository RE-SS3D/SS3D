using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using FishNet.Connection;
using SS3D.Logging;
using SS3D.Systems.PlayerControl.Messages;
using UnityEngine;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// Every client reports its frame rate, round trip and exception count once a minute
    /// (<see cref="ClientHealthReport"/>); the server logs one <c>ClientHealth</c> line per report with the player's ckey.
    /// </summary>
    public sealed partial class PlayerSubSystem
    {
        private const float ClientHealthIntervalSeconds = 60f;

        private CancellationTokenSource _clientHealthCts;

        public override void OnStartClient()
        {
            base.OnStartClient();

            // The host's own client shares the server's frames, which ServerPerf already reports.
            if (IsServerInitialized)
            {
                return;
            }

            _clientHealthCts = new CancellationTokenSource();
            ClientHealthLoop(_clientHealthCts.Token).Forget();
        }

        public override void OnStopClient()
        {
            _clientHealthCts?.Cancel();
            _clientHealthCts?.Dispose();
            _clientHealthCts = null;
            base.OnStopClient();
        }

        private async UniTaskVoid ClientHealthLoop(CancellationToken cancellationToken)
        {
            List<float> frameMs = new();
            float windowStart = Time.realtimeSinceStartup;
            int exceptionsAtStart = RuntimeLogHandler.TotalExceptions;

            while (!cancellationToken.IsCancellationRequested)
            {
                if (await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken).SuppressCancellationThrow())
                {
                    return;
                }

                frameMs.Add(Time.unscaledDeltaTime * 1000f);
                float now = Time.realtimeSinceStartup;
                if (now - windowStart < ClientHealthIntervalSeconds || !ClientManager.Started)
                {
                    continue;
                }

                float[] sorted = frameMs.ToArray();
                Array.Sort(sorted);
                int exceptions = RuntimeLogHandler.TotalExceptions;
                ClientManager.Broadcast(new ClientHealthReport
                {
                    Fps = sorted.Length / Mathf.Max(now - windowStart, 0.001f),
                    P95FrameMs = sorted[Mathf.Min(sorted.Length - 1, Mathf.CeilToInt(sorted.Length * 0.95f) - 1)],
                    MaxFrameMs = sorted[sorted.Length - 1],
                    RoundTripMs = (int)TimeManager.RoundTripTime,
                    Exceptions = exceptions - exceptionsAtStart,
                });

                frameMs.Clear();
                windowStart = now;
                exceptionsAtStart = exceptions;
            }
        }

        private void ProcessClientHealthReport(NetworkConnection conn, ClientHealthReport report, FishNet.Transporting.Channel channel)
        {
            Log.Information(this,
                "ClientHealth {ckey} fps={fps:F1} p95Ms={p95Ms:F1} maxMs={maxMs:F0} rttMs={rttMs} exceptions={exceptions} client={clientId}",
                Logs.ServerOnly, GetCkey(conn) ?? "?", report.Fps, report.P95FrameMs, report.MaxFrameMs, report.RoundTripMs,
                report.Exceptions, conn.ClientId);
        }
    }
}
