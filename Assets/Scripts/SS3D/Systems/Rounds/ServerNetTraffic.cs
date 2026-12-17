using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using FishNet.Connection;
using FishNet.Editing.NetworkProfiler;
using FishNet.Managing;
using FishNet.Managing.Statistic;
using FishNet.Object;
using LiteNetLib;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Networking;
using SS3D.Systems.PlayerControl;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// Server bandwidth lines for reading a playtest back, written with each <c>ServerPerf</c> line: one <c>ServerNet</c>
    /// line for the whole server (what FishNet sent and received, what went on the wire, the kinds of message, and the
    /// behaviours, broadcasts, spawned prefabs and objects that sent the most) and one <c>ClientNet</c> line per remote
    /// client (its share, the kinds it was sent, packet loss and round trip). The counts come from FishNet's
    /// <see cref="TrafficTap"/> (an SS3D patch) and LiteNetLib's own counters, both of which run in every build.
    /// </summary>
    internal sealed class ServerNetTraffic
    {
        private const int TopSources = 8;
        private const int TopObjects = 5;
        private const int TopInbound = 5;
        private const int TopClientKinds = 3;

        private readonly Dictionary<int, PeerCount> _peers = new();
        private readonly List<int> _gonePeers = new();
        private NetworkManager _network;
        private NetworkTrafficStatistics _statistics;
        private ulong _bytesIn;
        private ulong _bytesOut;
        private WireCount _wire;
        private bool _wireRead;

        /// <summary>Server only.</summary>
        public void Start(NetworkManager network)
        {
            _network = network;
            TrafficTap.Clear();
            TrafficTap.Enabled = true;

            // Boot.unity's StatisticsManager enables traffic statistics in every build (FishNet 4 turns them off by default).
            if (network.StatisticsManager != null && network.StatisticsManager.TryGetNetworkTrafficStatistics(out _statistics))
            {
                _statistics.SetUpdateServer(true);
                _statistics.OnNetworkTraffic += CountSocket;
            }

            ReadWire();
        }

        public void Stop()
        {
            TrafficTap.Enabled = false;
            TrafficTap.Clear();
            if (_statistics != null)
            {
                _statistics.OnNetworkTraffic -= CountSocket;
                _statistics = null;
            }

            _peers.Clear();
            _wireRead = false;
            _network = null;
        }

        /// <summary>Logs the window of <paramref name="seconds"/> and starts the next.</summary>
        public void Flush(object sender, float seconds)
        {
            if (_network == null || seconds <= 0f)
            {
                return;
            }

            WireCount wireDelta = ReadWire();

            Dictionary<ushort, long> kinds = new();
            foreach (KeyValuePair<(int ClientId, ushort Kind), long> sent in TrafficTap.OutboundByConnection)
            {
                kinds.TryGetValue(sent.Key.Kind, out long bytes);
                kinds[sent.Key.Kind] = bytes + sent.Value;
            }

            List<KeyValuePair<string, long>> outbound = new();
            List<KeyValuePair<string, long>> inbound = new();
            foreach (KeyValuePair<TrafficTap.SourceKey, long> source in TrafficTap.Sources)
            {
                (source.Key.Inbound ? inbound : outbound).Add(new(TrafficTap.SourceName(source.Key), source.Value));
            }

            List<KeyValuePair<string, long>> objects = new();
            foreach (KeyValuePair<NetworkObject, TrafficTap.ObjectBytes> sent in TrafficTap.Objects)
            {
                string name = sent.Key != null ? sent.Key.name : "despawned";
                objects.Add(new($"{name}#{sent.Value.ObjectId}", sent.Value.Bytes));
            }

            Log.Information(sender, "ServerNet outBytesPerSec={out} inBytesPerSec={in} wireOutBytesPerSec={wireOut} wireInBytesPerSec={wireIn} " +
                "lossPct={lossPct:F1} kinds={kinds} top={top} objects={objects} inTop={inTop} inKinds={inKinds} tapCallsPerSec={tapCalls}",
                Logs.ServerOnly, PerSecond((long)_bytesOut, seconds), PerSecond((long)_bytesIn, seconds),
                PerSecond(wireDelta.BytesSent, seconds), PerSecond(wireDelta.BytesReceived, seconds), wireDelta.LossPercent,
                Ranked(KindNames(kinds), seconds, int.MaxValue), Ranked(outbound, seconds, TopSources),
                Ranked(objects, seconds, TopObjects), Ranked(inbound, seconds, TopInbound),
                Ranked(KindNames(TrafficTap.InboundByKind), seconds, TopInbound), PerSecond(TrafficTap.Calls, seconds));

            FlushClients(sender, seconds);

            TrafficTap.Clear();
            _bytesIn = 0;
            _bytesOut = 0;
        }

        /// <summary>
        /// <paramref name="counts"/> as <c>name=bytesPerSecond</c>, busiest first, at most <paramref name="limit"/>
        /// of them and then the rest summed as <c>+N=…</c>; <c>-</c> when empty.
        /// </summary>
        internal static string Ranked(List<KeyValuePair<string, long>> counts, float seconds, int limit)
        {
            if (counts.Count == 0)
            {
                return "-";
            }

            counts.Sort((a, b) => b.Value.CompareTo(a.Value));
            StringBuilder text = new();
            long rest = 0;
            for (int i = 0; i < counts.Count; i++)
            {
                if (i >= limit)
                {
                    rest += counts[i].Value;
                    continue;
                }

                if (text.Length > 0)
                {
                    text.Append(',');
                }

                text.Append(counts[i].Key).Append('=').Append(PerSecond(counts[i].Value, seconds).ToString(CultureInfo.InvariantCulture));
            }

            if (counts.Count > limit)
            {
                text.Append(",+").Append(counts.Count - limit).Append('=').Append(PerSecond(rest, seconds).ToString(CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }

        private static long PerSecond(long bytes, float seconds) => (long)Math.Round(bytes / (double)seconds);

        private static List<KeyValuePair<string, long>> KindNames(Dictionary<ushort, long> kinds)
        {
            List<KeyValuePair<string, long>> named = new(kinds.Count);
            foreach (KeyValuePair<ushort, long> kind in kinds)
            {
                named.Add(new(TrafficTap.KindName(kind.Key), kind.Value));
            }

            return named;
        }

        private void FlushClients(object sender, float seconds)
        {
            SubSystems.TryGet(out PlayerSubSystem players);
            _gonePeers.Clear();
            _gonePeers.AddRange(_peers.Keys);

            foreach (NetworkConnection connection in _network.ServerManager.Clients.Values)
            {
                if (connection.IsLocalClient)
                {
                    continue;
                }

                List<KeyValuePair<string, long>> kinds = new();
                long sent = 0;
                foreach (KeyValuePair<(int ClientId, ushort Kind), long> count in TrafficTap.OutboundByConnection)
                {
                    if (count.Key.ClientId == connection.ClientId)
                    {
                        kinds.Add(new(TrafficTap.KindName(count.Key.Kind), count.Value));
                        sent += count.Value;
                    }
                }

                NetPeer peer = TransportTraffic.ToClient(_network, connection);
                WireCount wire = WireCount.Read(peer?.Statistics);
                WireCount wireDelta = wire;
                if (_peers.TryGetValue(connection.ClientId, out PeerCount last) && ReferenceEquals(last.Peer, peer))
                {
                    wireDelta = wire - last.Wire;
                }

                _peers[connection.ClientId] = new PeerCount { Peer = peer, Wire = wire };
                _gonePeers.Remove(connection.ClientId);

                Log.Information(sender, "ClientNet {ckey} outBytesPerSec={out} wireOutBytesPerSec={wireOut} wireInBytesPerSec={wireIn} " +
                    "wireOutPacketsPerSec={wireOutPackets} lossPct={lossPct:F1} rttMs={rttMs} kinds={kinds} client={clientId}",
                    Logs.ServerOnly, players != null ? players.GetCkey(connection) ?? "?" : "?", PerSecond(sent, seconds),
                    PerSecond(wireDelta.BytesSent, seconds), PerSecond(wireDelta.BytesReceived, seconds),
                    PerSecond(wireDelta.PacketsSent, seconds), wireDelta.LossPercent,
                    peer != null ? peer.RoundTripTime : -1, Ranked(kinds, seconds, TopClientKinds), connection.ClientId);
            }

            foreach (int gone in _gonePeers)
            {
                _peers.Remove(gone);
            }
        }

        /// <summary>The server socket's counts since the last read; zero on the first read, which only starts them.</summary>
        private WireCount ReadWire()
        {
            NetStatistics statistics = TransportTraffic.Server(_network);
            if (statistics == null)
            {
                return default;
            }

            WireCount wire = WireCount.Read(statistics);
            WireCount delta = _wireRead ? wire - _wire : default;
            _wire = wire;
            _wireRead = true;
            return delta;
        }

        private void CountSocket(uint tick, BidirectionalNetworkTraffic server, BidirectionalNetworkTraffic client)
        {
            _bytesIn += server.InboundBytes;
            _bytesOut += server.OutboundBytes;
        }

        private struct PeerCount
        {
            public NetPeer Peer;
            public WireCount Wire;
        }

        /// <summary>A reading of LiteNetLib's counters, which only count up.</summary>
        private readonly struct WireCount
        {
            public readonly long BytesSent;
            public readonly long BytesReceived;
            public readonly long PacketsSent;
            public readonly long PacketLoss;

            private WireCount(long bytesSent, long bytesReceived, long packetsSent, long packetLoss)
            {
                BytesSent = bytesSent;
                BytesReceived = bytesReceived;
                PacketsSent = packetsSent;
                PacketLoss = packetLoss;
            }

            public float LossPercent => PacketsSent > 0 ? PacketLoss * 100f / PacketsSent : 0f;

            public static WireCount Read(NetStatistics statistics) => statistics == null
                ? default
                : new WireCount(statistics.BytesSent, statistics.BytesReceived, statistics.PacketsSent, statistics.PacketLoss);

            public static WireCount operator -(WireCount now, WireCount then) => new(
                now.BytesSent - then.BytesSent, now.BytesReceived - then.BytesReceived,
                now.PacketsSent - then.PacketsSent, now.PacketLoss - then.PacketLoss);
        }
    }
}
