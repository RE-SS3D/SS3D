using System;
using System.Collections;
using System.Collections.Generic;
using FishNet.Authenticating;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using SS3D.Core.Settings;
using SS3D.Logging;
using UnityEngine;

namespace SS3D.Networking
{
    /// <summary>Client → server on connect: what this build speaks.</summary>
    public struct ProtocolHelloBroadcast : IBroadcast
    {
        public int Protocol;
        public string Version;
    }

    /// <summary>
    /// Client → server, just before <see cref="ProtocolHelloBroadcast"/>: the player's name, so the server can say who it
    /// rejected. Separate from the hello because the hello crosses versions; a server that doesn't know it skips it.
    /// </summary>
    public struct ProtocolIdentityBroadcast : IBroadcast
    {
        public string Ckey;
    }

    /// <summary>
    /// Client → server, just before <see cref="ProtocolHelloBroadcast"/>: the hash of the content both must hold alike
    /// (<see cref="ProtocolVersion.ContentHash"/>). Separate from the hello for the same reason as the identity.
    /// </summary>
    public struct ProtocolContentBroadcast : IBroadcast
    {
        public uint ContentHash;
    }

    /// <summary>
    /// Server → client: accept/reject plus the server's own build, so a rejected client can say why.
    /// Unlike every other message this one crosses versions, so its name and fields must not change.
    /// </summary>
    public struct ProtocolResultBroadcast : IBroadcast
    {
        public bool Accepted;
        public int ServerProtocol;
        public string ServerVersion;
    }

    /// <summary>
    /// FishNet authenticator that only admits clients whose <see cref="ProtocolVersion.Current"/> and
    /// <see cref="ProtocolVersion.ContentHash"/> match the server's. Installed at runtime by <see cref="EnsureOn"/> (no scene wiring), before
    /// any StartConnection. Host's local client goes through the same check and always passes.
    /// </summary>
    public sealed class ProtocolVersionAuthenticator : Authenticator
    {
        public override event Action<NetworkConnection, bool> OnAuthenticationResult;

        private static string LocalVersion => UnityEngine.Application.version;

        /// <summary>Server: names from <see cref="ProtocolIdentityBroadcast"/>, held until that connection's hello.</summary>
        private readonly Dictionary<NetworkConnection, string> _claimedCkeys = new();

        /// <summary>Server: content hashes from <see cref="ProtocolContentBroadcast"/>, held until that connection's hello.</summary>
        private readonly Dictionary<NetworkConnection, uint> _claimedContent = new();

        public static void EnsureOn(NetworkManager networkManager)
        {
            if (networkManager == null || networkManager.ServerManager.GetAuthenticator() != null)
            {
                return;
            }

            if (!networkManager.TryGetComponent(out ProtocolVersionAuthenticator authenticator))
            {
                authenticator = networkManager.gameObject.AddComponent<ProtocolVersionAuthenticator>();
            }

            networkManager.ServerManager.SetAuthenticator(authenticator);
        }

        public override void InitializeOnce(NetworkManager networkManager)
        {
            base.InitializeOnce(networkManager);
            NetworkManager.ClientManager.OnClientConnectionState += HandleClientConnectionState;
            NetworkManager.ServerManager.OnRemoteConnectionState += HandleRemoteConnectionState;
            NetworkManager.ServerManager.RegisterBroadcast<ProtocolIdentityBroadcast>(HandleIdentity, false);
            NetworkManager.ServerManager.RegisterBroadcast<ProtocolContentBroadcast>(HandleContent, false);
            NetworkManager.ServerManager.RegisterBroadcast<ProtocolHelloBroadcast>(HandleHello, false);
            NetworkManager.ClientManager.RegisterBroadcast<ProtocolResultBroadcast>(HandleResult);
            NetworkManager.ClientManager.RegisterBroadcast<DisconnectBroadcast>(HandleDisconnect);
            NetworkManager.ClientManager.RegisterBroadcast<LoginAcceptedBroadcast>(HandleLoginAccepted);
        }

        private void OnDestroy()
        {
            if (NetworkManager == null)
            {
                return;
            }

            NetworkManager.ClientManager.OnClientConnectionState -= HandleClientConnectionState;
            NetworkManager.ServerManager.OnRemoteConnectionState -= HandleRemoteConnectionState;
            NetworkManager.ServerManager.UnregisterBroadcast<ProtocolIdentityBroadcast>(HandleIdentity);
            NetworkManager.ServerManager.UnregisterBroadcast<ProtocolContentBroadcast>(HandleContent);
            NetworkManager.ServerManager.UnregisterBroadcast<ProtocolHelloBroadcast>(HandleHello);
            NetworkManager.ClientManager.UnregisterBroadcast<ProtocolResultBroadcast>(HandleResult);
            NetworkManager.ClientManager.UnregisterBroadcast<DisconnectBroadcast>(HandleDisconnect);
            NetworkManager.ClientManager.UnregisterBroadcast<LoginAcceptedBroadcast>(HandleLoginAccepted);
        }

        private void HandleClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState != LocalConnectionState.Started)
            {
                return;
            }

            ConnectionNotices.Clear();
            NetworkManager.ClientManager.Broadcast(new ProtocolIdentityBroadcast { Ckey = LocalPlayer.Ckey });
            NetworkManager.ClientManager.Broadcast(new ProtocolContentBroadcast { ContentHash = ProtocolVersion.ContentHash });
            NetworkManager.ClientManager.Broadcast(new ProtocolHelloBroadcast
            {
                Protocol = ProtocolVersion.Current,
                Version = LocalVersion,
            });
        }

        private void HandleRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState == RemoteConnectionState.Stopped)
            {
                _claimedCkeys.Remove(conn);
                _claimedContent.Remove(conn);
            }
        }

        private void HandleContent(NetworkConnection conn, ProtocolContentBroadcast content, Channel channel)
        {
            if (!conn.IsAuthenticated)
            {
                _claimedContent[conn] = content.ContentHash;
            }
        }

        private void HandleIdentity(NetworkConnection conn, ProtocolIdentityBroadcast identity, Channel channel)
        {
            if (!conn.IsAuthenticated)
            {
                _claimedCkeys[conn] = identity.Ckey;
            }
        }

        private void HandleHello(NetworkConnection conn, ProtocolHelloBroadcast hello, Channel channel)
        {
            // Clients from before the identity broadcast send no name.
            string ckey = _claimedCkeys.Remove(conn, out string claimed) && !string.IsNullOrEmpty(claimed) ? claimed : "?";
            if (conn.IsAuthenticated)
            {
                ConnectionNotices.Disconnect(conn, DisconnectCode.Kicked, "duplicate protocol hello");
                return;
            }

            // A client at this protocol always sends its content first; one that didn't is from before the check.
            bool sentContent = _claimedContent.Remove(conn, out uint content);
            bool protocolMatches = hello.Protocol == ProtocolVersion.Current;
            bool accepted = protocolMatches && sentContent && content == ProtocolVersion.ContentHash;
            if (!accepted)
            {
                string reason = protocolMatches
                    ? ProtocolVersion.DescribeContentMismatch(LocalVersion, hello.Version, hello.Protocol)
                    : ProtocolVersion.Describe(LocalVersion, ProtocolVersion.Current, hello.Version, hello.Protocol);
                Log.Warning(this, "Rejected client {clientId} {ckey} from {connectionAddress}: {reason}", Logs.Important,
                    conn.ClientId, ckey, conn.GetAddress(), reason);
            }

            // Send before the result: a rejected connection is disconnected (non-immediately) by ServerManager.
            NetworkManager.ServerManager.Broadcast(conn, new ProtocolResultBroadcast
            {
                Accepted = accepted,
                ServerProtocol = ProtocolVersion.Current,
                ServerVersion = LocalVersion,
            }, false);
            OnAuthenticationResult?.Invoke(conn, accepted);
        }

        private void HandleResult(ProtocolResultBroadcast result, Channel channel)
        {
            if (result.Accepted)
            {
                return;
            }

            // The result's fields can't change, so a rejection at the same protocol can only be the content check.
            string reason = result.ServerProtocol == ProtocolVersion.Current
                ? ProtocolVersion.DescribeContentMismatch(result.ServerVersion, LocalVersion, ProtocolVersion.Current)
                : ProtocolVersion.Describe(result.ServerVersion, result.ServerProtocol, LocalVersion, ProtocolVersion.Current);
            ConnectionNotices.Record(DisconnectCode.VersionMismatch, reason);
            Log.Error(this, "{reason}", Logs.Important, reason);
        }

        private void HandleDisconnect(DisconnectBroadcast notice, Channel channel)
        {
            ConnectionNotices.Record(notice.Code, notice.Text);
            Log.Information(this, "Server is disconnecting us: {reason}", Logs.Important, ConnectionNotices.LastReason);
            NetworkManager.ClientManager.StopConnection();
        }

        /// <summary>Server: the fallback for a client that was told to leave and doesn't.</summary>
        internal void CloseAfterGrace(NetworkConnection conn) => StartCoroutine(CloseAfterGraceRoutine(conn));

        private static IEnumerator CloseAfterGraceRoutine(NetworkConnection conn)
        {
            yield return new WaitForSecondsRealtime(ConnectionNotices.GraceSeconds);
            if (conn.IsActive)
            {
                conn.Disconnect(false);
            }
        }

        private void HandleLoginAccepted(LoginAcceptedBroadcast accepted, Channel channel) => ConnectionNotices.RaiseLoginAccepted();
    }
}
