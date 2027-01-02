using System.Collections;
using Coimbra;
using Coimbra.Services.Events;
using FishNet;
using SS3D.Application.Events;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Networking;
using SS3D.Networking.Settings;
using SS3D.Systems.Entities;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Roles;
using SS3D.Systems.Rounds;
using SS3D.Systems.Rounds.Messages;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The editor toolbar's Quickplay run: makes this process the host, readies the local player as soon as the lobby is
    /// up, starts the round and skips its warmup once the station has loaded. It acts once; after that the session
    /// behaves like any other hosted one. A role picked in the toolbar is forced on the local player first. Getting there is the normal boot with the intro skipped
    /// (<c>SceneSubSystem</c>, <c>IntroUIHelper</c>), which starts the session.
    /// <para>
    /// <see cref="Bootstrap.SystemsBootstrap"/> creates it only while
    /// <see cref="Application.MultiplayerPlayModePlayer.IsQuickplay"/>.
    /// </para>
    /// </summary>
    [ProcessScoped("quickplay driver; it starts sessions")]
    public sealed class QuickplaySubSystem : SubSystem
    {
        private const string LoopbackAddress = "127.0.0.1";

        private bool _started;
        private (NetworkType Type, string Address)? _previousNetworkSettings;

        protected override void OnAwake()
        {
            base.OnAwake();

            AddHandle(ApplicationInitializing.AddListener(HandleApplicationInitializing));
        }

        protected override void OnDestroyed()
        {
            // NetworkSettings is an asset: Play Mode writes would otherwise outlive the session.
            if (_previousNetworkSettings is { } previous)
            {
                NetworkSettings settings = ScriptableSettings.GetOrFind<NetworkSettings>();
                settings.NetworkType = previous.Type;
                settings.ServerAddress = previous.Address;
            }

            base.OnDestroyed();
        }

        private void HandleApplicationInitializing(ref EventContext context, in ApplicationInitializing e)
        {
            // ApplicationInitializing can fire again after a disconnect; the player is on their own by then.
            if (_started)
            {
                return;
            }

            _started = true;

            // Quickplay always hosts, whatever the toolbar's network dropdown says.
            NetworkSettings settings = ScriptableSettings.GetOrFind<NetworkSettings>();
            _previousNetworkSettings = (settings.NetworkType, settings.ServerAddress);
            settings.NetworkType = NetworkType.Host;
            settings.ServerAddress = LoopbackAddress;

            StartCoroutine(StartRoundWhenInLobby());
        }

        private IEnumerator StartRoundWhenInLobby()
        {
            Player player = null;
            ReadyPlayersSubSystem readyPlayers = null;
            RoundSubSystem rounds = null;
            RoleSubSystem roles = null;
            // A poll, not SubSystems.WaitForRegistered: this starts before the session it waits for, whose start cancels
            // waits made earlier, and it waits for the server and the local player too.
            yield return new WaitUntil(() => SubSystems.TryGet(out readyPlayers)
                && SubSystems.TryGet(out rounds) && rounds.IsServerInitialized
                && SubSystems.TryGet(out roles) && roles.IsServerInitialized
                && TryGetLocalPlayer(out player));

            if (Application.MultiplayerPlayModePlayer.QuickplayRole is { } role && !roles.ForceRole(player.Ckey, role))
            {
                Log.Warning(this, "Quickplay can't force the role {role}: it isn't registered. Your job preferences apply.",
                    Logs.Important, role);
            }

            InstanceFinder.ClientManager.Broadcast(new ChangePlayerReadyMessage(player.Ckey, true));
            yield return new WaitUntil(() => readyPlayers.IsReady(player));

            // False when a round is already under way, such as one the server's auto-start began.
            if (!rounds.ServerRoundAdminAction(RoundAdminAction.Start, null))
            {
                yield break;
            }

            // The start loads the station first, then counts down; a failed load drops back to Stopped.
            yield return new WaitUntil(() => rounds.CurrentRoundState is RoundState.WarmingUp or RoundState.Ongoing
                || rounds.CurrentStationLoadState is StationLoadState.Failed or StationLoadState.Unplayable);

            if (rounds.CurrentStationLoadState is StationLoadState.Failed or StationLoadState.Unplayable)
            {
                Log.Warning(this, "Quickplay stopped: the station did not load. The lobby's server settings say why.",
                    Logs.Important);
                yield break;
            }

            rounds.ServerRoundAdminAction(RoundAdminAction.ForceStart, null);
        }

        /// <summary>The host's own player, once it has logged in and can ready up.</summary>
        private static bool TryGetLocalPlayer(out Player player)
        {
            player = SubSystems.TryGet(out PlayerSubSystem players) && InstanceFinder.ClientManager != null
                ? players.GetPlayer(InstanceFinder.ClientManager.Connection)
                : null;

            return player != null && !string.IsNullOrEmpty(player.Ckey);
        }
    }
}
