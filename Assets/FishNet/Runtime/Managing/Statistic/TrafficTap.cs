using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Transporting;

namespace FishNet.Managing.Statistic
{
    /// <summary>
    /// SS3D patch: server traffic counters that work in every build. FishNet's own per-packet statistics compile out of
    /// release and headless server builds (<c>DEVELOPMENT &amp;&amp; !UNITY_SERVER</c>), name RPCs only in the editor, and
    /// skip spawns and server broadcasts. This counts what the server sends and receives three ways: every message by kind
    /// and connection (<see cref="CountOutbound"/>, at the one place a server message enters a connection's buffer),
    /// the sending behaviour type, broadcast or spawned prefab (<see cref="AddSource"/>, at the send sites), and the sending
    /// object. Off until SS3D's telemetry turns it on; main thread only.
    /// </summary>
    public static class TrafficTap
    {
        /// <summary>Kind for an RPC sent through an RPC link, whose packet id is the link's index rather than a <see cref="PacketId"/>.</summary>
        public const ushort LinkedRpcKind = 0xFFFE;

        /// <summary>One sender: a behaviour type (with its RPC hash for RPCs), a broadcast type or a spawned prefab.</summary>
        public readonly struct SourceKey : IEquatable<SourceKey>
        {
            public readonly bool Inbound;
            public readonly ushort Kind;
            public readonly Type Type;
            public readonly uint Detail;

            public SourceKey(bool inbound, ushort kind, Type type, uint detail)
            {
                Inbound = inbound;
                Kind = kind;
                Type = type;
                Detail = detail;
            }

            // Hand-rolled: HashCode.Combine and Type's == made a counted send several times slower on Mono.
            public bool Equals(SourceKey other) => Inbound == other.Inbound && Kind == other.Kind && ReferenceEquals(Type, other.Type) && Detail == other.Detail;

            public override bool Equals(object obj) => obj is SourceKey other && Equals(other);

            public override int GetHashCode()
            {
                int type = Type is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Type);
                return (type * 397) ^ (int)(Detail * 31) ^ (Kind << 1) ^ (Inbound ? 1 : 0);
            }
        }

        /// <summary>Bytes an object sent, with its id kept for once it is gone.</summary>
        public struct ObjectBytes
        {
            public long Bytes;
            public int ObjectId;
        }

        private sealed class ReferenceComparer : IEqualityComparer<NetworkObject>
        {
            public static readonly ReferenceComparer Instance = new();

            public bool Equals(NetworkObject x, NetworkObject y) => ReferenceEquals(x, y);

            public int GetHashCode(NetworkObject obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }

        public static bool Enabled { get; set; }

        /// <summary>How many counts were taken, so the line can show what the tap itself costs (a count is a few hundred ns).</summary>
        public static long Calls { get; private set; }

        /// <summary>Outbound bytes by (client id, kind).</summary>
        public static readonly Dictionary<(int ClientId, ushort Kind), long> OutboundByConnection = new();

        /// <summary>Inbound bytes by kind, all clients.</summary>
        public static readonly Dictionary<ushort, long> InboundByKind = new();

        public static readonly Dictionary<SourceKey, long> Sources = new();

        /// <remarks>Keyed by reference: UnityEngine.Object equality goes native and cost most of a call.</remarks>
        public static readonly Dictionary<NetworkObject, ObjectBytes> Objects = new(ReferenceComparer.Instance);

        /// <summary>A spawned prefab's name by prefab id, filled on its first spawn (the instance may be gone by the next read).</summary>
        public static readonly Dictionary<uint, string> PrefabNames = new();

        /// <summary>Empties every counter; <see cref="PrefabNames"/> stays.</summary>
        public static void Clear()
        {
            Calls = 0;
            OutboundByConnection.Clear();
            InboundByKind.Clear();
            Sources.Clear();
            Objects.Clear();
        }

        /// <summary>A readable kind: the <see cref="PacketId"/> name, or <c>LinkedRpc</c>.</summary>
        public static string KindName(ushort kind) => kind == LinkedRpcKind ? "LinkedRpc" : ((PacketId)kind).ToString();

        /// <summary>
        /// A readable sender: the kind, then the type (a broadcast handler's message type) or the prefab, then an RPC's
        /// hash, which <c>NetworkBehaviour</c> numbers per class.
        /// </summary>
        public static string SourceName(SourceKey key)
        {
            string kind = KindName(key.Kind);
            if (key.Type == null)
            {
                return key.Kind == (ushort)PacketId.ObjectSpawn && PrefabNames.TryGetValue(key.Detail, out string prefab) ? $"{kind}:{prefab}" : kind;
            }

            Type type = key.Type;
            if (type.IsGenericType && type.GetGenericArguments().Length == 1)
            {
                type = type.GetGenericArguments()[0];
            }

            bool rpc = key.Kind is (ushort)PacketId.ServerRpc or (ushort)PacketId.ObserversRpc or (ushort)PacketId.TargetRpc
                or (ushort)PacketId.Replicate or (ushort)PacketId.Reconcile;
            return rpc ? $"{kind}:{type.Name}#{key.Detail}" : $"{kind}:{type.Name}";
        }

        /// <summary>A server message <paramref name="segment"/> queued for <paramref name="connection"/>, counted by its first packet id.</summary>
        internal static void CountOutbound(ArraySegment<byte> segment, NetworkConnection connection)
        {
            if (!Enabled || connection == null || connection.IsLocalClient || segment.Count < 2)
            {
                return;
            }

            Calls++;

            ushort kind = (ushort)(segment.Array[segment.Offset] | (segment.Array[segment.Offset + 1] << 8));
            if (kind == (ushort)PacketId.Split)
            {
                return;
            }

            if (kind > (ushort)PacketId.Version)
            {
                kind = LinkedRpcKind;
            }

            (int, ushort) key = (connection.ClientId, kind);
            OutboundByConnection.TryGetValue(key, out long bytes);
            OutboundByConnection[key] = bytes + segment.Count;
        }

        /// <summary>A client message of <paramref name="bytes"/>, packet id included.</summary>
        internal static void CountInbound(PacketId kind, int bytes)
        {
            if (!Enabled || bytes <= 0)
            {
                return;
            }

            Calls++;

            ushort key = (ushort)kind > (ushort)PacketId.Version ? LinkedRpcKind : (ushort)kind;
            InboundByKind.TryGetValue(key, out long total);
            InboundByKind[key] = total + bytes;
        }

        /// <summary><paramref name="bytes"/> sent (all recipients together) or received for one sender, and for <paramref name="networkObject"/> when outbound.</summary>
        internal static void AddSource(bool inbound, PacketId kind, Type type, uint detail, int bytes, NetworkObject networkObject = null)
        {
            if (!Enabled || bytes <= 0)
            {
                return;
            }

            Calls++;

            SourceKey key = new(inbound, (ushort)kind, type, detail);
            Sources.TryGetValue(key, out long total);
            Sources[key] = total + bytes;

            if (!inbound && networkObject is not null)
            {
                Objects.TryGetValue(networkObject, out ObjectBytes objectBytes);
                objectBytes.Bytes += bytes;
                objectBytes.ObjectId = networkObject.ObjectId;
                Objects[networkObject] = objectBytes;
            }
        }

        /// <summary>A spawn or despawn of <paramref name="networkObject"/> written for one connection, <paramref name="bytes"/> long.</summary>
        internal static void AddSpawn(NetworkObject networkObject, bool spawn, int bytes)
        {
            if (!Enabled || bytes <= 0 || networkObject == null)
            {
                return;
            }

            if (!spawn)
            {
                AddSource(inbound: false, PacketId.ObjectDespawn, type: null, detail: 0, bytes);
                return;
            }

            uint prefab = networkObject.PrefabId;
            if (!PrefabNames.ContainsKey(prefab))
            {
                PrefabNames[prefab] = networkObject.gameObject.name.Replace("(Clone)", string.Empty);
            }

            AddSource(inbound: false, PacketId.ObjectSpawn, type: null, prefab, bytes);
        }
    }
}
