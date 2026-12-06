using System;
using FishNet.Connection;
using FishNet.Managing.Timing;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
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
        /// <summary>The owner's client reports its round trip at most this often (seconds): "refreshed every few seconds".</summary>
        private const float PingReportSeconds = 4f;

        /// <summary>The server takes a report no faster than this (seconds), whatever the client sends.</summary>
        public const float PingAcceptSeconds = 1f;

        /// <summary>A report is clamped to this many ms, so a bad client can't write nonsense for everyone to read.</summary>
        public const int MaxPingMs = 9999;

        private readonly SyncVar<string> _ckey = new(string.Empty);

        /// <summary>The owner's last reported round trip to the server in ms; -1 until the first report.</summary>
        private readonly SyncVar<int> _pingMs = new(-1);

        /// <summary>The owner's connection is the host's own client (listen server), set by the server.</summary>
        private readonly SyncVar<bool> _isSessionHost = new();

        /// <summary>Owner client: the clock whose round trip updates are being reported, so the same one is unhooked.</summary>
        private TimeManager _pingClock;

        /// <summary>Owner client: the next time a report may go out.</summary>
        private float _nextPingReport;

        /// <summary>Server: the next time a report is taken.</summary>
        private float _nextPingAccepted;

        protected override void OnAwake()
        {
            base.OnAwake();
            _ckey.OnChange += SyncCkey;
        }

        /// <summary>
        /// The round trip to the server in ms as this player's client last reported it (refreshed every few seconds), or
        /// -1 until it has. The host's own client plays on the server, so its figure stays 0 and the UI says "local".
        /// </summary>
        public int PingMs => _pingMs.Value;

        /// <summary>
        /// True for the player running the server (a listen server's own client); false on a dedicated server, where
        /// nobody hosts. Named apart from FishNet's obsolete <c>IsHost</c>.
        /// </summary>
        public bool IsSessionHost => _isSessionHost.Value;

        public override void OnOwnershipServer(NetworkConnection prevOwner)
        {
            base.OnOwnershipServer(prevOwner);

            // Every change of owner starts the connection afresh: a reconnecting player reports again, and the host
            // needs no report at all (it never leaves the machine).
            bool host = Owner.IsValid && Owner.IsHost;
            _isSessionHost.Value = host;
            _pingMs.Value = host ? 0 : -1;
            _nextPingAccepted = 0f;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            SetPingReporting(IsOwner);
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            SetPingReporting(IsOwner);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            SetPingReporting(false);
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            SetPingReporting(false);
        }

        /// <summary>Owner client: starts or stops sending the client's measured round trip to the server.</summary>
        private void SetPingReporting(bool on)
        {
            if (on == (_pingClock != null))
            {
                return;
            }

            if (!on)
            {
                _pingClock.OnRoundTripTimeUpdated -= HandleRoundTripTimeUpdated;
                _pingClock = null;
                return;
            }

            _pingClock = TimeManager;
            if (_pingClock == null)
            {
                return;
            }

            _nextPingReport = 0f;
            _pingClock.OnRoundTripTimeUpdated += HandleRoundTripTimeUpdated;
        }

        private void HandleRoundTripTimeUpdated(long roundTripMs)
        {
            if (Time.unscaledTime < _nextPingReport)
            {
                return;
            }

            _nextPingReport = Time.unscaledTime + PingReportSeconds;
            CmdReportPing((int)Math.Clamp(roundTripMs, 0L, MaxPingMs));
        }

        /// <summary>
        /// Client -> server: this client's round trip to the server in ms, which the server replicates to everyone.
        /// Only the owner may send it, and a report that comes too soon, or from the host, is dropped.
        /// </summary>
        [ServerRpc]
        private void CmdReportPing(int pingMs)
        {
            if (TryAcceptPingReport(pingMs, _isSessionHost.Value, Time.unscaledTime, ref _nextPingAccepted, out int accepted))
            {
                _pingMs.Value = accepted;
            }
        }

        /// <summary>
        /// The server's rule for a ping report, pure so it can be tested: the host's is dropped (it stays "local"), one
        /// that comes within <see cref="PingAcceptSeconds"/> of the last one taken is dropped, and the rest are clamped
        /// to 0..<see cref="MaxPingMs"/>. Moves <paramref name="nextAccepted"/> on only when the report is taken.
        /// </summary>
        public static bool TryAcceptPingReport(int reportedMs, bool fromHost, float now, ref float nextAccepted, out int pingMs)
        {
            pingMs = 0;
            if (fromHost || now < nextAccepted)
            {
                return false;
            }

            nextAccepted = now + PingAcceptSeconds;
            pingMs = Math.Clamp(reportedMs, 0, MaxPingMs);
            return true;
        }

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
