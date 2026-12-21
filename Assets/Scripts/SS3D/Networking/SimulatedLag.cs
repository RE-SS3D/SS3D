#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using FishNet.Managing;
using FishNet.Transporting;
using LiteNetLib;

namespace SS3D.Networking
{
    /// <summary>
    /// Extra round trip on this client, for testing how the game plays at a given ping (the editor toolbar's Network
    /// Settings, or the <c>lag</c> console command). LiteNetLib's own simulator holds each packet the client's socket
    /// receives, so the transport's pings carry the delay too: <see cref="TransportRoundTrip"/>, the ping readout, the
    /// Players tab and the server's reach and airlock leads all see it as real lag. FishNet's latency simulator would
    /// not, since it delays sends above the transport. All of the lag sits on the way to the client, which a round
    /// trip can't tell apart from real lag; a server or host never simulates any.
    /// LiteNetLib compiles the simulator only with <c>DEBUG</c>: the editor and development builds (<see cref="Available"/>).
    /// </summary>
    public static class SimulatedLag
    {
        /// <summary>The most this adds, so a typo can't freeze the session.</summary>
        public const int MaxRoundTripMs = 2000;

        private static NetworkManager Watched;

        /// <summary>False in a release build, where LiteNetLib leaves its simulator out.</summary>
        public static bool Available =>
#if DEBUG
            true;
#else
            false;
#endif

        /// <summary>Extra round trip in ms; 0 is off.</summary>
        public static int RoundTripMs { get; private set; }

        /// <summary>Each packet's delay varies by up to this much either side, in ms. Unreliable packets then arrive out of order.</summary>
        public static int JitterMs { get; private set; }

        /// <summary>Share of received packets dropped, in percent.</summary>
        public static int LossPercent { get; private set; }

        public static bool IsOn => RoundTripMs > 0 || LossPercent > 0;

        /// <summary>A short label for menus and the console: "150 ms ±20, 2% loss", or "off".</summary>
        public static string Describe()
        {
            if (!IsOn) return "off";
            string text = $"{RoundTripMs} ms";
            if (JitterMs > 0) text += $" ±{JitterMs}";
            if (LossPercent > 0) text += $", {LossPercent}% loss";
            return text;
        }

        /// <summary>Sets the lag and applies it at once to a connected client on <paramref name="network"/>, or else the one session start watches.</summary>
        public static void Set(int roundTripMs, int jitterMs = 0, int lossPercent = 0, NetworkManager network = null)
        {
            RoundTripMs = Math.Clamp(roundTripMs, 0, MaxRoundTripMs);
            JitterMs = Math.Clamp(jitterMs, 0, RoundTripMs);
            LossPercent = Math.Clamp(lossPercent, 0, 100);
            Apply(network);
        }

        /// <summary>Applies the lag each time <paramref name="network"/>'s client connects: Tugboat makes a new socket per connection.</summary>
        public static void EnsureOn(NetworkManager network)
        {
            if (network == null || network == Watched) return;
            if (Watched != null) Watched.ClientManager.OnClientConnectionState -= HandleClientConnectionState;
            Watched = network;
            network.ClientManager.OnClientConnectionState += HandleClientConnectionState;
        }

        private static void HandleClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Started) Apply(Watched);
        }

        private static void Apply(NetworkManager network)
        {
            if (network == null) network = Watched;
            if (network == null || network.IsServerStarted) return;
            NetManager socket = TransportRoundTrip.SocketManager(network, server: false);
            if (socket == null) return;
            // Left on at zero once used, so packets it already holds are still let through when it is turned off.
            socket.SimulateLatency = socket.SimulateLatency || RoundTripMs > 0;
            socket.SimulationMinLatency = RoundTripMs - JitterMs;
            socket.SimulationMaxLatency = RoundTripMs + JitterMs;
            socket.SimulatePacketLoss = LossPercent > 0;
            socket.SimulationPacketLossChance = LossPercent;
        }
    }
}
