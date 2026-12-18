using System;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Entities;
using SS3D.Systems.PlayerControl.Messages;
using UnityEngine;
using UnityEngine.Profiling;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// A remote client that is leaking (<see cref="HeapTripwire"/>, fed each <c>ClientHealth</c> minute) counts what it
    /// holds (<see cref="HeapCensus"/>), counts again a minute later, and sends both (<see cref="ClientHeapReport"/>):
    /// the server logs a <c>ClientHeap</c> line per stage and the client writes the full text to its own log. A leak
    /// raises no error, so without this the next one is again only a number in the health line.
    /// </summary>
    public sealed partial class PlayerSubSystem
    {
        private const int HeapCensusEntries = 30;
        private const int MaxHeapCensusLength = 2000;

        private readonly HeapTripwire _heapTripwire = new();
        private HeapCensus _heapCensusAtTrip;

        /// <summary>
        /// Called after each health report with its heap; sends stage 1 on the trip and stage 2 the minute after. A census
        /// that throws (out of memory, a broken static initializer) is reported as such and never ends the health loop.
        /// </summary>
        private void WatchClientHeap(float heapMb, float fps)
        {
            int stage = _heapCensusAtTrip != null ? 2 : 1;
            try
            {
                WatchClientHeapUnguarded(heapMb, fps);
            }
            catch (Exception exception)
            {
                _heapCensusAtTrip = null;
                Log.Error(this, exception, "Client heap census failed at stage {stage}", Logs.ClientOnly, stage);
                SendClientHeap(stage, $"census failed: {exception.GetType().Name}", heapMb, fps,
                    HeapCensus.Of(Array.Empty<object>(), Array.Empty<Type>(), _ => false), null, null);
            }
        }

        private void WatchClientHeapUnguarded(float heapMb, float fps)
        {
            if (_heapCensusAtTrip != null)
            {
                HeapCensus now = HeapCensus.TakeLive();
                SendClientHeap(2, "a minute after the trip", heapMb, fps, now, null, HeapCensus.Growth(_heapCensusAtTrip, now, HeapCensusEntries));
                _heapCensusAtTrip = null;
                return;
            }

            if (!_heapTripwire.Feed(heapMb, out string reason))
            {
                return;
            }

            _heapCensusAtTrip = HeapCensus.TakeLive();
            SendClientHeap(1, reason, heapMb, fps, _heapCensusAtTrip, _heapCensusAtTrip.Top(HeapCensusEntries), null);
        }

        private void SendClientHeap(int stage, string reason, float heapMb, float fps, HeapCensus census, string top, string growth)
        {
            ClientHeapReport report = new()
            {
                Stage = stage,
                Reason = reason,
                HeapMb = heapMb,
                MonoReservedMb = Profiler.GetMonoHeapSizeLong() / (1024f * 1024f),
                NativeMb = Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f),
                Fps = fps,
                Context = ClientHeapContext(),
                CensusMs = census.Milliseconds,
                ObjectsVisited = census.ObjectsVisited,
                Truncated = census.Truncated,
                Top = top ?? string.Empty,
                Growth = growth ?? string.Empty,
            };

            Log.Warning(this, "Client heap stage {stage}: {reason}. heap {heapMb:F0} MB, reserved {reservedMb:F0} MB, native {nativeMb:F0} MB, {context}; " +
                "census {censusMs:F0} ms over {objects} objects. Largest: {top} Grew: {growth}",
                Logs.ClientOnly, stage, reason, heapMb, report.MonoReservedMb, report.NativeMb, report.Context, census.Milliseconds,
                census.ObjectsVisited, report.Top, report.Growth);
            ClientManager.Broadcast(report);
        }

        private string ClientHeapContext()
        {
            string controls = SubSystems.TryGet(out EntitySubSystem entities) && entities.TryGetSpawnedEntity(ClientManager.Connection, out Entity entity)
                ? entity.name
                : "nothing (lobby)";
            return $"controls {controls}, vsync {QualitySettings.vSyncCount}, frameCap {UnityEngine.Application.targetFrameRate}, " +
                $"up {Time.realtimeSinceStartup / 60f:F0} min";
        }

        private void ProcessClientHeapReport(NetworkConnection conn, ClientHeapReport report, FishNet.Transporting.Channel channel)
        {
            Log.Warning(this,
                "ClientHeap {ckey} stage={stage} reason={reason} heapMb={heapMb:F0} reservedMb={reservedMb:F0} nativeMb={nativeMb:F0} fps={fps:F0} " +
                "censusMs={censusMs:F0} objects={objects} truncated={truncated} context={context} top={top} growth={growth} client={clientId}",
                Logs.ServerOnly, GetCkey(conn) ?? "?", report.Stage, Clip(report.Reason, MaxPhaseNameLength), report.HeapMb, report.MonoReservedMb,
                report.NativeMb, report.Fps, report.CensusMs, report.ObjectsVisited, report.Truncated, Clip(report.Context, MaxSystemFieldLength * 2),
                Clip(report.Top, MaxHeapCensusLength), Clip(report.Growth, MaxHeapCensusLength), conn.ClientId);
        }
    }
}
