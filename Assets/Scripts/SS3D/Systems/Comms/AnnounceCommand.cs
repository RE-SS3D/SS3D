using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.PlayerControl;

namespace SS3D.Systems.Comms
{
    /// <summary>Client → server <c>/announce</c>; the server resolves the sender from the connection.</summary>
    public struct AnnouncementRequest : IBroadcast
    {
        public string Text;
    }

    /// <summary>
    /// The admins' <c>/announce</c> (comms.md §8). It comes from the connection, not a body's
    /// <see cref="LocalSpeechEmitter"/>, so an admin needs no headset, voice or body to use it.
    /// </summary>
    public static class AnnounceCommand
    {
        public const string RefusedNotice = "Only admins can use /announce.";

        /// <summary>Client: asks for an all-station announcement; the server refuses anyone but an admin.</summary>
        public static void Request(string text)
        {
            if (!CommsSubSystem.TryNormalizeText(text, out text) || InstanceFinder.ClientManager == null || !InstanceFinder.ClientManager.Started)
            {
                return;
            }

            InstanceFinder.ClientManager.Broadcast(new AnnouncementRequest { Text = text });
        }

        /// <summary>
        /// Client: a line from the lobby/Escape Chat tab or the OOC column's field. <c>/announce</c> goes to the station;
        /// the rest routes by <see cref="ComposeTargets.RouteChatTab"/>.
        /// </summary>
        public static void SendChatTab(CommsSubSystem comms, OocChannel selected, string text)
        {
            if (CommsComposePrefix.TrySplit(text, out string token, out string body)
                && comms.TryResolveComposePrefix(token, out CommsChannel channel)
                && channel.Kind == CommsChannelKind.Announcement)
            {
                Request(body);
                return;
            }

            ComposeRoute route = ComposeTargets.RouteChatTab(selected, text);
            comms.SendOoc(route.Ooc ?? selected, route.Body, route.Target);
        }

        /// <summary>Server: announces for an admin's connection; anyone else gets a notice.</summary>
        public static void ServerHandle(CommsSubSystem comms, NetworkConnection conn, string text)
        {
            if (!comms.IsServerInitialized || conn == null || !SubSystems.TryGet(out PlayerSubSystem players))
            {
                return;
            }

            string ckey = players.GetCkey(conn);
            if (string.IsNullOrEmpty(ckey) || !CommsSubSystem.TryNormalizeText(text, out text))
            {
                return;
            }

            if (!SubSystems.TryGet(out PermissionSubSystem permissions) || !permissions.IsAtLeast(ckey, ServerRoleTypes.Administrator))
            {
                comms.SendOocNoticeTo(conn, RefusedNotice);
                return;
            }

            CommsChannel channel = comms.ChannelSettings != null ? comms.ChannelSettings.AnnouncementChannel : null;
            if (channel == null && !comms.TryGetChannel("StationAlerts", out channel))
            {
                return;
            }

            CommsMessage message = new()
            {
                ChannelId = channel.name,
                Sender = AnnouncementSignature.CentralCommandSender,
                Text = text,
                Kind = CommsChannelKind.Announcement,
            };

            // A ghost still has its character's mind, so it must not sign with that name.
            if (!GhostObserverCondition.ConnectionIsGhost(conn)
                && SubSystems.TryGet(out EntitySubSystem entities)
                && entities.TryGetSpawnedEntity(conn, out Entity body)
                && body.Mind != null)
            {
                message.Sender = body.Mind.DisplayName;
                message = AnnouncementSignature.Sign(message, body);
            }

            comms.BroadcastCommsMessage($"{message.Sender}/{ckey}", message);
        }
    }
}
