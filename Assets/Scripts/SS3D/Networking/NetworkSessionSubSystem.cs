using Coimbra;
using Coimbra.Services.Events;
using FishNet;
using FishNet.Managing;
using FishNet.Transporting;
using SS3D.Application.Events;
using SS3D.Attributes;
using SS3D.Core.Behaviours;
using SS3D.Core.Settings;
using SS3D.Logging;
using SS3D.Networking.Settings;
using System;
using System.Collections;
using SS3D.Data.Generated;
using UnityEngine;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

namespace SS3D.Networking
{
    /// <summary>
    /// Helps the NetworkManager to understand what we should do in this instance,
    /// if we are a server, or a client, and process respective data.
    /// </summary>
    [ProcessScoped("starts and leaves sessions, so it outlives them")]
    public sealed class NetworkSessionSubSystem : SubSystem
    {
        /// <summary>A dedicated server build starts its session at boot; a player, even one run as a server, waits to be told.</summary>
        public static bool StartsAtBoot =>
#if UNITY_SERVER
            true;
#else
            false;
#endif

        /// <summary>How long a socket goes without data before it drops the peer (Boot.unity's Tugboat had 15 on FishNet 3).</summary>
        public const float SocketTimeoutSeconds = 15f;

        /// <summary>
        /// The most movement inputs the server holds per client body (FishNet's default is 15). FishNet's server never works
        /// off extra inputs (DropExcessiveReplicates, which stops a client from speeding by sending more); it only drops the
        /// oldest past this cap. A burst after a hitch or a load therefore kept the queue near 15, and the server's copy of that
        /// body ~0.4 s behind its owner, for the rest of the session: reach checks refused the owner's clicks. At 5 (2 buffered,
        /// ~100 ms of jitter on top) a burst costs the inputs past it, which the reconcile corrects, and no speed.
        /// </summary>
        public const byte ServerInputQueueCap = 5;

        /// <summary>
        /// The most network ticks an overloaded server runs in one frame (0.33 s of them, as Unity's physics allows itself).
        /// Past it the game slows down, instead of each frame's catch-up making the next one longer. A lone hitch, as at round
        /// start, is still caught up in full. Server only: a client that dropped ticks snapped its own player back.
        /// </summary>
        public const byte ServerCatchUpTicks = 10;

        public NetworkType NetworkType;

        public string ServerAddress;
        public ushort Port;

        private bool _leaving;

        /// <summary>Set while a host waits for its server to start before connecting the local client.</summary>
        private NetworkManager _hostServerManager;

        /// <summary>
        /// How many times a host starts its own client. Its server loads the station on the main thread right after it
        /// starts (6-7 s in the editor), longer than the client's ~5 s of connection attempts, so the first one can fail.
        /// </summary>
        private const int HostClientAttempts = 4;

        /// <summary>Set while a host watches its own client's first connection.</summary>
        private NetworkManager _hostClientManager;

        private int _hostClientAttemptsLeft;

        protected override void OnAwake()
        {
            base.OnAwake();

#if UNITY_SERVER
            // Dedicated servers skip the Intro scene (the only place that otherwise calls
            // StartNetworkSession), so start listening for connections here instead.
            AddHandle(ApplicationInitializing.AddListener(HandleApplicationInitializing));
#endif
        }

#if UNITY_SERVER
        private void HandleApplicationInitializing(ref EventContext context, in ApplicationInitializing applicationInitializing)
        {
            StartNetworkSession();
        }
#endif

        /// <summary>
        /// Serilog file-sink name for the current <see cref="NetworkSettings.NetworkType"/> /
        /// ckey. Called from <see cref="CommandLine.CommandLineArgsSubSystem"/> after CLI args
        /// have mutated those settings — registering this on
        /// <see cref="ApplicationPreInitializing"/> raced with CLI processing and could pick
        /// Host's <c>LogHost.json</c> even when <c>-serveronly</c>/<c>-ip=</c> later set
        /// DedicatedServer/Client (the multiplayer harness then waits forever on
        /// <c>LogServer.json</c>/<c>LogClient&lt;ckey&gt;.json</c>).
        /// </summary>
        public static string GetFileLogName(NetworkSettings networkSettings)
        {
            switch (networkSettings.NetworkType)
            {
                case NetworkType.DedicatedServer:
                    return "LogServer.json";
                case NetworkType.Client:
                    return "LogClient" + networkSettings.Ckey + ".json";
                case NetworkType.Host:
                    return "LogHost.json";
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        /// <summary>
        /// Uses the processed args to proceed with game network initialization
        /// </summary>
        public void StartNetworkSession()
        {
            NetworkManager networkManager = InstanceFinder.NetworkManager;
            if (networkManager == null)
            {
                Log.Error(this, "No NetworkManager found; cannot start network session", Logs.Important);
                return;
            }

            // Tugboat 4.x no longer serializes a timeout and defaults both sockets to 1800 s; keep FishNet 3's 15 s.
            networkManager.TransportManager.Transport.SetTimeout(SocketTimeoutSeconds, true);
            networkManager.TransportManager.Transport.SetTimeout(SocketTimeoutSeconds, false);
            InstanceFinder.PredictionManager.SetMaximumServerReplicates(ServerInputQueueCap);
            networkManager.TimeManager.ServerCatchUpLimit = ServerCatchUpTicks;

            ClientConnectionRecovery.EnsureOn(networkManager);
            SimulatedLag.EnsureOn(networkManager);
            ProtocolVersionAuthenticator.EnsureOn(networkManager);

            NetworkSettings networkSettings = ScriptableSettings.GetOrFind<NetworkSettings>();
            NetworkType = networkSettings.NetworkType;
            ServerAddress = networkSettings.ServerAddress;
            Port = Convert.ToUInt16(networkSettings.ServerPort);

            ClientConnectionRecovery recovery = networkManager.GetComponent<ClientConnectionRecovery>();

            // Re-entry while Connecting/Online/Disconnecting (or transport Starting/Started/Stopping)
            // is what storms "Failed to start the client connection" on Boot/Intro reload.
            if (recovery != null && !recovery.CanStart)
            {
                Log.Warning(this, "Skipping StartNetworkSession: session {state}", Logs.Important, recovery.State);
                return;
            }

            Log.Debug(this, "Initializing network session", Logs.Important);

            LocalPlayer.UpdateCkey(networkSettings.Ckey);
            string ckey = networkSettings.Ckey;

            recovery?.NotifySessionStartAttempted();

            // Dedicated Server build target defines UNITY_SERVER, which makes FishNet auto-start
            // the transport on Boot (default port). Stop that so Host/Client use NetworkSettings.
            StopAutoStartedConnections(networkManager);

            switch (NetworkType)
            {
                case NetworkType.DedicatedServer:
                    Log.Information(this, "Hosting a new headless server on port {port}", Logs.Important, Port);
                    if (!networkManager.ServerManager.StartConnection(Port))
                    {
                        LogIfConnectionFailedToStart("server", false);
                        recovery?.NotifySessionStartFailed();
                    }

                    break;
                case NetworkType.Client:
                    Log.Information(this, "Joining server {serverAddress}:{port} as {ckey}", Logs.Important, ServerAddress, Port, ckey);
                    if (!networkManager.ClientManager.StartConnection(ServerAddress, Port))
                    {
                        LogIfConnectionFailedToStart("client", false);
                        recovery?.NotifySessionStartFailed();
                    }

                    break;
                case NetworkType.Host:
                    // Built -host bats historically omit -ip=; ResetOnBuiltApplication clears
                    // ServerAddress. Empty → LiteNetLib DNS (IPv6-first) → link-local fe80::…
                    // instead of loopback; host client then flaps and the session drops.
                    string hostClientAddress = string.IsNullOrWhiteSpace(ServerAddress)
                        ? "127.0.0.1"
                        : ServerAddress;
                    ServerAddress = hostClientAddress;
                    networkSettings.ServerAddress = hostClientAddress;
                    Log.Information(this, "Hosting a new server on port {port} (local client {address})", Logs.Important, Port, hostClientAddress);
                    StartHost(networkManager, recovery);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }

            NetworkSessionStartedEvent networkSessionStartedEvent = new(ckey, NetworkType);
            networkSessionStartedEvent.Invoke(this);
        }

        /// <summary>
        /// Starts the server, and the local client only once the server reports Started. Tugboat accepts a
        /// connection request on the main thread, and a client gives up after ~5s (LiteNetLib's 10 attempts
        /// 500ms apart); starting both at once lost that race whenever the Intro load held the main thread
        /// longer, as on a cold first launch (the Windows updater e2e saw 6.8s).
        /// </summary>
        private void StartHost(NetworkManager networkManager, ClientConnectionRecovery recovery)
        {
            StopWaitingForHostServer();
            _hostServerManager = networkManager;
            networkManager.ServerManager.OnServerConnectionState += HandleHostServerConnectionState;
            if (!networkManager.ServerManager.StartConnection(Port))
            {
                StopWaitingForHostServer();
                LogIfConnectionFailedToStart("server", false);
                recovery?.NotifySessionStartFailed();
            }
        }

        private void HandleHostServerConnectionState(ServerConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Started)
            {
                NetworkManager networkManager = _hostServerManager;
                StopWaitingForHostServer();
                _hostClientAttemptsLeft = HostClientAttempts;
                StartHostClient(networkManager);
            }
            else if (args.ConnectionState == LocalConnectionState.Stopped)
            {
                // The server failed or was stopped before it started; ClientConnectionRecovery handles the state.
                StopWaitingForHostServer();
            }
        }

        private void StartHostClient(NetworkManager networkManager)
        {
            _hostClientAttemptsLeft--;
            StopWatchingHostClient();
            _hostClientManager = networkManager;
            networkManager.ClientManager.OnClientConnectionState += HandleHostClientConnectionState;
            if (!networkManager.ClientManager.StartConnection(ServerAddress, Port))
            {
                StopWatchingHostClient();
                LogIfConnectionFailedToStart("client", false);
                networkManager.GetComponent<ClientConnectionRecovery>()?.NotifySessionStartFailed();
            }
        }

        /// <summary>The host's client stopped before it connected while its server still runs: try again next frame.</summary>
        private void HandleHostClientConnectionState(ClientConnectionStateArgs args)
        {
            NetworkManager networkManager = _hostClientManager;
            if (args.ConnectionState == LocalConnectionState.Started)
            {
                StopWatchingHostClient();
                return;
            }

            if (args.ConnectionState != LocalConnectionState.Stopped)
            {
                return;
            }

            StopWatchingHostClient();
            if (_leaving || _hostClientAttemptsLeft <= 0 || networkManager == null || !networkManager.IsServerStarted)
            {
                return;
            }

            Log.Warning(this, "The local client couldn't reach its own server (busy loading); starting it again, {left} attempts left", Logs.Important, _hostClientAttemptsLeft);
            StartCoroutine(StartHostClientNextFrame(networkManager));
        }

        private IEnumerator StartHostClientNextFrame(NetworkManager networkManager)
        {
            yield return null;
            if (!_leaving && networkManager != null && networkManager.IsServerStarted)
            {
                StartHostClient(networkManager);
            }
        }

        private void StopWatchingHostClient()
        {
            if (_hostClientManager != null)
            {
                _hostClientManager.ClientManager.OnClientConnectionState -= HandleHostClientConnectionState;
                _hostClientManager = null;
            }
        }

        private void StopWaitingForHostServer()
        {
            if (_hostServerManager != null)
            {
                _hostServerManager.ServerManager.OnServerConnectionState -= HandleHostServerConnectionState;
                _hostServerManager = null;
            }
        }

        /// <summary>
        /// Transport.StartConnection() returns false without throwing when it can't start - either the
        /// connection is already Starting/Started (e.g. something else already called StartConnection
        /// on this transport), or the underlying socket bind itself failed (e.g. the OS port is already
        /// bound by another process). This would otherwise fail completely silently, since the "Hosting
        /// a new headless server" log above is written unconditionally before any of this is known.
        /// </summary>
        private void LogIfConnectionFailedToStart(string role, bool started)
        {
            if (!started)
            {
                Log.Error(this, "Failed to start the {role} connection on port {port}. Either it was already starting/started, or the port is already bound by another process.", Logs.Important, role, Port);
            }
        }

        /// <summary>
        /// UNITY_SERVER also makes FishNet auto-start the transport on Boot.unity's own
        /// ServerManager (its own StartOnHeadless option) using the scene-configured default port,
        /// racing with StartNetworkSession here. Stop any such stray connection first so this method
        /// remains the single source of truth for what actually gets started and on what port.
        /// </summary>
        private static void StopAutoStartedConnections(NetworkManager networkManager)
        {
            // Started alone misses Starting — a second StartNetworkSession during Starting
            // skips Stop and StartConnection returns false ("already starting/started").
            LocalConnectionState clientState = networkManager.TransportManager.Transport.GetConnectionState(false);
            if (clientState == LocalConnectionState.Starting || clientState == LocalConnectionState.Started)
            {
                networkManager.ClientManager.StopConnection();
            }

            LocalConnectionState serverState = networkManager.TransportManager.Transport.GetConnectionState(true);
            if (serverState == LocalConnectionState.Starting || serverState == LocalConnectionState.Started)
            {
                Log.Warning(typeof(NetworkSessionSubSystem),
                    "Stopping a server that was already started (often UNITY_SERVER / Dedicated Server build target auto-start). Switch the Editor build target to Standalone for normal Host play.");
                networkManager.ServerManager.StopConnection(true);
            }
        }

        /// <summary>
        /// Ends this client's session, and the local server when hosting, then opens the main menu
        /// (the Launcher scene; <c>MainMenuSubSystem</c> shows itself there). FishNet first swaps the
        /// scenes for Empty on the stop, so the menu loads only after that has landed.
        /// </summary>
        public void LeaveToMainMenu()
        {
            if (!_leaving)
            {
                StartCoroutine(LeaveToMainMenuRoutine());
            }
        }

        private IEnumerator LeaveToMainMenuRoutine()
        {
            _leaving = true;
            Log.Information(this, "Leaving the session for the main menu", Logs.Important);

            // A chosen leave is not a lost connection. The menu keeps this set while it is open.
            ClientConnectionRecovery.FailureUiOwnedElsewhere = true;
            NetworkManager networkManager = InstanceFinder.NetworkManager;
            if (networkManager != null)
            {
                ClientConnectionRecovery.EnsureOn(networkManager);
                ClientConnectionRecovery.Instance.ArmEmptyOfflineScene();
                if (networkManager.ServerManager.Started)
                {
                    networkManager.ServerManager.StopConnection(true);
                }

                if (networkManager.ClientManager.Started)
                {
                    ConnectionNotices.MarkLeavingByChoice();
                    networkManager.ClientManager.StopConnection();
                }

                float deadline = Time.realtimeSinceStartup + 10f;
                while (Time.realtimeSinceStartup < deadline
                    && (networkManager.TransportManager.Transport.GetConnectionState(false) != LocalConnectionState.Stopped
                        || networkManager.TransportManager.Transport.GetConnectionState(true) != LocalConnectionState.Stopped
                        || UnitySceneManager.GetActiveScene().name != Scenes.Empty))
                {
                    yield return null;
                }
            }

            UnitySceneManager.LoadScene(Scenes.Launcher);
            _leaving = false;
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            StopWaitingForHostServer();
            StopWatchingHostClient();
        }

        private void OnApplicationQuit()
        {
            CloseNetworkSession();
            InstanceFinder.ServerManager.StopConnection(true);
        }

        /// <summary>
        ///Shuts down client and server to ensure no lingering connections
        /// </summary>
        public void CloseNetworkSession()
        {
            NetworkManager networkManager = InstanceFinder.NetworkManager;
            if (networkManager == null)
            {
                Log.Warning(this, "No NetworkManager found", Logs.Important);
                return;
            }

            Log.Debug(this, "Closing network session", Logs.Important);
            networkManager.TransportManager.Transport.Shutdown();
        }
    }
}