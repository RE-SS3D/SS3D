using System;
using FishNet;
using FishNet.Connection;
using FishNet.Managing.Server;
using FishNet.Transporting;
using SS3D.Core;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Rounds;
using SS3D.Systems.Settings;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Carries each player's answer to the lobby's notice from their settings to the server, when they join and whenever
    /// they change it. <see cref="StationAiSubSystem"/> ticks both ends; a host has both.
    /// </summary>
    public sealed class StationAiConsentLink
    {
        private readonly Action<string, bool> _answered;
        private ServerManager _listeningTo;
        private bool? _sent;
        private string _sentFor;

        /// <param name="answered">Server: an account allows its words to be sent, or doesn't.</param>
        public StationAiConsentLink(Action<string, bool> answered)
        {
            _answered = answered;
        }

        public void TickServer()
        {
            if (_listeningTo == InstanceFinder.ServerManager) return;
            StopListening();
            _listeningTo = InstanceFinder.ServerManager;
            _listeningTo.RegisterBroadcast<StationAiConsentMessage>(HandleAnswer);
        }

        public void TickClient()
        {
            // The server can't tell who answers before it knows this player.
            if (!InstanceFinder.IsClientStarted || !SubSystems.TryGet(out PlayerSubSystem players)
                || players.GetPlayer(InstanceFinder.ClientManager.Connection) == null)
            {
                _sent = null;
                return;
            }

            if (!SubSystems.TryGet(out ServerSettingsService server) || !SubSystems.TryGet(out PlayerSettingsSubSystem settings)) return;
            string service = server.ChatService;
            if (service != _sentFor) _sent = null;
            _sentFor = service;
            // Nobody counts as having said yes until they do, so without an answer there is nothing to send.
            if (settings.Settings.AnswerTo(service) is not { } allows || allows == _sent) return;
            _sent = allows;
            InstanceFinder.ClientManager.Broadcast(new StationAiConsentMessage { Service = service, Allows = allows });
        }

        public void StopListening()
        {
            if (_listeningTo != null) _listeningTo.UnregisterBroadcast<StationAiConsentMessage>(HandleAnswer);
            _listeningTo = null;
        }

        private void HandleAnswer(NetworkConnection sender, StationAiConsentMessage message, Channel channel)
        {
            // The server may have changed service while it was on its way. The player hears of that and answers again.
            if (!SubSystems.TryGet(out ServerSettingsService server) || string.IsNullOrEmpty(server.ChatService) || message.Service != server.ChatService) return;
            string account = SubSystems.TryGet(out PlayerSubSystem players) ? players.GetCkey(sender) : null;
            if (!string.IsNullOrEmpty(account)) _answered(account, message.Allows);
        }
    }
}
