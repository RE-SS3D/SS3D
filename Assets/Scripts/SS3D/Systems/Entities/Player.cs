#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System;
using FishNet.Connection;
using FishNet.Managing.Timing;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Networking;
using SS3D.Systems.Screens;
using UnityEngine;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Unique, persistent object that the player owns. Server purpose of holding relevant data of a specific player.
    /// It also carries what everyone may know about the connection: whether it hosts the server and its round trip
    /// to the server (the lobby's Players tab).
    /// </summary>
    public sealed class Player : NetworkActor
    {
        /// <summary>The server re-reads each connection's round trip this often (seconds): "refreshed every few seconds".</summary>
        public const float PingRefreshSeconds = 4f;

        /// <summary>A reading is clamped to this many ms, so the row never needs more than four digits.</summary>
        public const int MaxPingMs = 9999;

        private readonly SyncVar<string> _ckey = new(string.Empty);

        /// <summary>The owner's round trip to the server in ms as the server last read it; -1 until it has one.</summary>
        private readonly SyncVar<int> _pingMs = new(-1);

        /// <summary>The owner's connection is the host's own client (listen server), set by the server.</summary>
        private readonly SyncVar<bool> _isSessionHost = new();

        /// <summary>Server: the clock whose ticks drive the ping refresh, so the same one is unhooked.</summary>
        private TimeManager _pingClock;

        /// <summary>Server: the next time the round trip is read.</summary>
        private float _nextPingRefresh;

        protected override void OnAwake()
        {
            base.OnAwake();
            _ckey.OnChange += SyncCkey;
        }

        /// <summary>
        /// The owner's round trip to the server in ms, read by the server from the transport (refreshed every few
        /// seconds), or -1 until it has been. The host's own client plays on the server, so its figure stays 0 and
        /// the UI says "local".
        /// </summary>
        public int PingMs => _pingMs.Value;

        /// <summary>
        /// True for the player running the server (a listen server's own client); false on a dedicated server, where
        /// nobody hosts. Named apart from FishNet's obsolete <c>IsHost</c>.
        /// </summary>
        public bool IsSessionHost => _isSessionHost.Value;

        public override void OnStartServer()
        {
            base.OnStartServer();
            SetPingRefresh(true);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            SetPingRefresh(false);
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            SetPingRefresh(false);
        }

        public override void OnOwnershipServer(NetworkConnection prevOwner)
        {
            base.OnOwnershipServer(prevOwner);

            // Every change of owner starts the connection afresh: a reconnecting player is read again at once, and
            // the host needs no reading at all (it never leaves the machine).
            bool host = Owner.IsValid && Owner.IsHost;
            _isSessionHost.Value = host;
            _pingMs.Value = host ? 0 : -1;
            _nextPingRefresh = 0f;
        }

        /// <summary>Server: starts or stops reading the owner's round trip on the tick.</summary>
        private void SetPingRefresh(bool on)
        {
            if (on == (_pingClock != null))
            {
                return;
            }

            if (!on)
            {
                _pingClock.OnTick -= HandlePingTick;
                _pingClock = null;
                return;
            }

            _pingClock = TimeManager;
            if (_pingClock == null)
            {
                return;
            }

            _nextPingRefresh = 0f;
            _pingClock.OnTick += HandlePingTick;
        }

        /// <summary>
        /// Server: every <see cref="PingRefreshSeconds"/>, read the owner's round trip from the transport. FishNet's
        /// own RTT exists only on the client and counts whole server ticks, so it shows a busy server as lag; the
        /// transport's figure is the network delay alone.
        /// </summary>
        private void HandlePingTick()
        {
            if (Time.unscaledTime < _nextPingRefresh || _isSessionHost.Value || !Owner.IsValid)
            {
                return;
            }

            _nextPingRefresh = Time.unscaledTime + PingRefreshSeconds;
            _pingMs.Value = PingFromTransport(TransportRoundTrip.ToClient(NetworkManager, Owner));
        }

        /// <summary>
        /// The figure everyone reads for a transport reading: -1 ("unknown") when there is none (another transport, or
        /// the peer isn't connected), else the reading clamped to 0..<see cref="MaxPingMs"/>.
        /// </summary>
        public static int PingFromTransport(int? roundTripMs) =>
            roundTripMs.HasValue ? Math.Clamp(roundTripMs.Value, 0, MaxPingMs) : -1;

        /// <summary>
        /// Unique client key, originally used in BYOND's user management, nostalgically used.
        /// </summary>
        public string Ckey => _ckey.Value;

        /// <summary>
        /// This the owner of this object is the local connection.
        /// </summary>
        public bool IsLocalConnection => Owner == LocalConnection;

        [Server]
        public void SetCkey(string ckey)
        {
            _ckey.Value = ckey;
        }

        /// <summary>
        /// Used by FishNet Networking to update the variable and sync it across instances.
        /// This is also called by the server when the client enters the server to update his data.
        /// </summary>
        public void SyncCkey(string oldCkey, string newCkey, bool asServer)
        {
            gameObject.name = "Player - " + _ckey.Value;
        }
    }
}
