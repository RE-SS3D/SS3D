using FishNet.Connection;
using FishNet.Managing;
using LiteNetLib;

namespace SS3D.Networking
{
    /// <summary>
    /// The server transport's own counters: bytes and packets as they go on the wire, LiteNetLib's headers, acks and
    /// resends included, and packets lost. LiteNetLib keeps them only while <c>EnableStatistics</c> is on (off by
    /// default), so the first call switches it on. Every method returns null when the transport is not Tugboat.
    /// </summary>
    public static class TransportTraffic
    {
        /// <summary>Server: the whole socket's counters since they were switched on.</summary>
        public static NetStatistics Server(NetworkManager network)
        {
            NetManager manager = Enabled(network);
            return manager?.Statistics;
        }

        /// <summary>Server: <paramref name="connection"/>'s peer, whose counters run from when it connected.</summary>
        public static NetPeer ToClient(NetworkManager network, NetworkConnection connection)
        {
            if (connection == null || !connection.IsValid)
            {
                return null;
            }

            NetPeer peer = Enabled(network)?.GetPeerById(connection.ClientId);
            return peer != null && peer.ConnectionState == ConnectionState.Connected ? peer : null;
        }

        private static NetManager Enabled(NetworkManager network)
        {
            NetManager manager = TransportRoundTrip.SocketManager(network, server: true);
            if (manager != null)
            {
                manager.EnableStatistics = true;
            }

            return manager;
        }
    }
}
