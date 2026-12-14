using System.Reflection;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting.Tugboat;
using LiteNetLib;

namespace SS3D.Networking
{
    /// <summary>
    /// The transport's round-trip time, in ms. LiteNetLib times each ping with a stopwatch on its receive thread, once
    /// a second, and averages them over about 3 s. Unlike FishNet's <c>TimeManager.RoundTripTime</c> it is not counted
    /// in whole ticks and holds no server frame time, so it is the network delay alone, measured the way the server
    /// list measures its ping. Every method returns null when the transport is not Tugboat or the peer isn't connected.
    /// </summary>
    public static class TransportRoundTrip
    {
        /// <summary>
        /// Tugboat keeps its LiteNetLib manager internal (<c>CommonSocket.NetManager</c>); reading it by reflection
        /// leaves the vendored FishNet code untouched. Null if a FishNet upgrade renames it, and then every reading is
        /// null too.
        /// </summary>
        private static readonly FieldInfo SocketNetManagerField =
            typeof(CommonSocket).GetField("NetManager", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>Client: the round trip to the server.</summary>
        public static int? ToServer(NetworkManager network)
        {
            NetManager manager = SocketManager(network, server: false);
            return Connected(manager?.FirstPeer);
        }

        /// <summary>
        /// Server: the round trip to <paramref name="connection"/>. Tugboat uses the LiteNetLib peer id as the
        /// connection id, so the peer is looked up by it.
        /// </summary>
        public static int? ToClient(NetworkManager network, NetworkConnection connection)
        {
            if (connection == null || !connection.IsValid)
            {
                return null;
            }

            NetManager manager = SocketManager(network, server: true);
            return Connected(manager?.GetPeerById(connection.ClientId));
        }

        internal static NetManager SocketManager(NetworkManager network, bool server)
        {
            Tugboat tugboat = network != null ? network.TransportManager.GetTransport<Tugboat>() : null;
            if (tugboat == null || SocketNetManagerField == null)
            {
                return null;
            }

            CommonSocket socket = server ? tugboat.ServerSocket : tugboat.ClientSocket;
            return SocketNetManagerField.GetValue(socket) as NetManager;
        }

        private static int? Connected(NetPeer peer) =>
            peer != null && peer.ConnectionState == ConnectionState.Connected ? peer.RoundTripTime : null;
    }
}
