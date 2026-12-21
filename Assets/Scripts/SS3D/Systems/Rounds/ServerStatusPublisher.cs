#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Linq;
using FishNet;
using FishNet.Managing;
using FishNet.Transporting.Tugboat.Server;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Networking;
using SS3D.Networking.Status;
using SS3D.Systems.PlayerControl;
using UnityEngine;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// Answers the main menu's status query (<see cref="ServerStatusPacket"/>) on the game port while
    /// this process runs a server (dedicated or host). The reply is rebuilt here on the main thread
    /// once a second; the transport's handler runs on its receive thread (so a probe is answered the
    /// moment it arrives, not at the next server tick) and only reads the cached bytes. Process-wide, created by <c>SystemsBootstrap</c>.
    /// </summary>
    [ProcessScoped("publishes this process's server status")]
    public sealed class ServerStatusPublisher : SubSystem
    {
        private const float RefreshSeconds = 1f;
        private static volatile byte[] Reply;
        private static volatile byte[] ProbeReply;
        private float _nextRefresh;

        protected override void OnAwake()
        {
            base.OnAwake();
            ServerSocket.UnconnectedRequestHandler = HandleRequest;
        }

        protected override void OnDestroyed()
        {
            if (ServerSocket.UnconnectedRequestHandler == HandleRequest)
            {
                ServerSocket.UnconnectedRequestHandler = null;
            }

            Reply = null;
            ProbeReply = null;
            base.OnDestroyed();
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextRefresh)
            {
                return;
            }

            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            if (NetworkManager.Instances.Count > 0 && InstanceFinder.IsServerStarted)
            {
                ServerStatus status = CurrentStatus();
                Reply = ServerStatusPacket.EncodeReply(status);
                ProbeReply = ServerStatusPacket.EncodeReply(status, 0);
            }
            else
            {
                Reply = null;
                ProbeReply = null;
            }
        }

        private static ServerStatus CurrentStatus()
        {
            string name = ServerInfoText.DefaultName;
            int cap = ServerSettings.Default.PlayerCap;
            if (SubSystems.TryGet(out ServerSettingsService service))
            {
                ServerSettings settings = service.Current;
                if (!string.IsNullOrWhiteSpace(settings.ServerName))
                {
                    name = settings.ServerName;
                }

                cap = service.PlayerCap;
            }

            int players = SubSystems.TryGet(out PlayerSubSystem playerSubSystem) ? playerSubSystem.OnlinePlayers.Count() : 0;
            return new ServerStatus(ProtocolVersion.Current, UnityEngine.Application.version, name, players, cap);
        }

        /// <summary>Runs on the transport's receive thread: only reads the cached bytes, never Unity state.</summary>
        private static byte[] HandleRequest(byte[] request)
        {
            if (ServerStatusPacket.TryReadRequestNonce(request, out uint nonce))
            {
                byte[] template = ProbeReply;
                return template == null ? null : ServerStatusPacket.WithNonce(template, nonce);
            }

            return ServerStatusPacket.IsRequest(request) ? Reply : null;
        }
    }
}
