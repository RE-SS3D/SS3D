using Coimbra;
using FishNet;
using FishNet.Connection;
using FishNet.Transporting;
using JetBrains.Annotations;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Permissions;
using SS3D.Systems.Comms.Events;
using SS3D.Systems.Entities;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Hub for local speech (proximity ObserversRpc) and non-positional radio/announcements
    /// (FishNet broadcast to <see cref="CommsAudience"/>). See Documents/design/comms.md §3–§8.
    /// </summary>
    public partial class CommsSubSystem : NetworkSubSystem
    {
        public const int MaxMessageLength = 256;

        /// <summary>
        /// Raised on every client that receives a local speech line.
        /// </summary>
        public Action<Entity, SpeechEvent> OnLocalSpeechReceived;

        /// <summary>
        /// Raised on every client that receives a non-positional comms message (radio / announce).
        /// </summary>
        public Action<CommsMessage> OnCommsMessageReceived;

        private readonly Dictionary<string, CommsChannel> _channelsById = new();
        private readonly CommsServerLog _serverLog = new();
        private CommsChannels _channelSettings;

        public CommsChannels ChannelSettings => _channelSettings;

        protected override void OnAwake()
        {
            base.OnAwake();
            EnsureChannelRegistry();
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();

            EnsureChannelRegistry();

            InstanceFinder.ClientManager.RegisterBroadcast<CommsMessage>(OnClientReceiveCommsMessage);
            InstanceFinder.ServerManager.RegisterBroadcast<CommsMessage>(OnServerReceiveCommsMessage);
            RegisterOocBroadcasts();
            RegisterStationCueBroadcast();
            RegisterDeviceSpeechBroadcast();
            ListenForRoundStartSpawns();
            InstanceFinder.ServerManager.RegisterBroadcast<AnnouncementRequest>(OnServerReceiveAnnouncement);
        }

        private void EnsureChannelRegistry()
        {
            if (_channelSettings == null)
            {
                _channelSettings = ScriptableSettings.GetOrFind<CommsChannels>();
            }

            _channelsById.Clear();

            if (_channelSettings != null && _channelSettings.AllChannels != null)
            {
                foreach (CommsChannel channel in _channelSettings.AllChannels)
                {
                    if (channel == null)
                    {
                        continue;
                    }

                    _channelsById[channel.name] = channel;
                }
            }

            if (_channelsById.Count == 0)
            {
                RecoverChannelsFromLoadedAssets();
            }

            // Still empty (common right after Chat→Comms script swap in Editor) — load from disk.
#if UNITY_EDITOR
            if (_channelsById.Count == 0)
            {
                RecoverChannelsFromAssetDatabase();
            }
#endif

            if (_channelSettings != null && _channelSettings.AllChannels != null
                && _channelSettings.AllChannels.Count == 0 && _channelsById.Count > 0)
            {
                _channelSettings.AllChannels.AddRange(_channelsById.Values);
                if (_channelSettings.AnnouncementChannel == null
                    && _channelsById.TryGetValue("StationAlerts", out CommsChannel alerts))
                {
                    _channelSettings.AnnouncementChannel = alerts;
                }
            }
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "Finds loaded CommsChannel assets, not scene objects: a fallback when the channel settings list is empty (TECH_DEBT 1.12).")]
        private void RecoverChannelsFromLoadedAssets()
        {
            foreach (CommsChannel channel in Resources.FindObjectsOfTypeAll<CommsChannel>())
            {
                if (channel == null || string.IsNullOrEmpty(channel.name))
                {
                    continue;
                }

                _channelsById[channel.name] = channel;
            }
        }

#if UNITY_EDITOR
        private void RecoverChannelsFromAssetDatabase()
        {
            string[] guids = UnityEditor.AssetDatabase.FindAssets(
                "t:CommsChannel", new[] { "Assets/Content/Data/Comms/Channels" });
            foreach (string guid in guids)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                CommsChannel channel = UnityEditor.AssetDatabase.LoadAssetAtPath<CommsChannel>(path);
                if (channel == null || string.IsNullOrEmpty(channel.name))
                {
                    continue;
                }

                _channelsById[channel.name] = channel;
            }
        }
#endif

        /// <summary>Writable radio channels for Tab compose (Local is not included).</summary>
        public List<CommsChannel> GetWritableRadioChannels()
        {
            EnsureChannelRegistry();
            List<CommsChannel> result = new();
            foreach (CommsChannel channel in _channelsById.Values)
            {
                if (channel.Kind == CommsChannelKind.Radio
                    && !channel.CodeOnlyChannel
                    && channel.AvailableInCompose)
                {
                    result.Add(channel);
                }
            }

            result.Sort(CommsChannel.CompareInCompose);
            return result;
        }

        /// <summary>
        /// Resolve a T-compose slash token (<c>eng</c>, <c>announce</c>) or radio key (<c>:e</c>) to a player-writable channel.
        /// </summary>
        public bool TryResolveComposePrefix(string token, out CommsChannel channel)
        {
            channel = null;
            if (string.IsNullOrWhiteSpace(token))
            {
                return false;
            }

            EnsureChannelRegistry();
            string needle = token.Trim().ToLowerInvariant();
            foreach (CommsChannel candidate in _channelsById.Values)
            {
                if (candidate == null || !candidate.IsComposePrefixWritable())
                {
                    continue;
                }

                if (candidate.AnswersTo(needle))
                {
                    channel = candidate;
                    return true;
                }
            }

            return false;
        }

        public override void OnStopNetwork()
        {
            UnregisterOocBroadcasts();
            UnregisterStationCueBroadcast();
            UnregisterDeviceSpeechBroadcast();
            if (InstanceFinder.ClientManager != null)
            {
                InstanceFinder.ClientManager.UnregisterBroadcast<CommsMessage>(OnClientReceiveCommsMessage);
            }

            if (InstanceFinder.ServerManager != null)
            {
                InstanceFinder.ServerManager.UnregisterBroadcast<CommsMessage>(OnServerReceiveCommsMessage);
                InstanceFinder.ServerManager.UnregisterBroadcast<AnnouncementRequest>(OnServerReceiveAnnouncement);
            }

            base.OnStopNetwork();
        }

        public bool TryGetChannel(string id, out CommsChannel channel) =>
            _channelsById.TryGetValue(id, out channel);

        /// <summary>
        /// Server-only: validates and dispatches a local speech line from the given emitter.
        /// </summary>
        public void HandleSpeakRequest(LocalSpeechEmitter emitter, string text, SpeechMode mode)
        {
            if (!IsServerInitialized || emitter == null || !emitter.CanSpeak)
            {
                return;
            }

            if (!TryNormalizeText(text, out text))
            {
                return;
            }

            text = emitter.ServerImpair(text, MaxMessageLength);

            // An emote is never free text: it goes through EmoteServer, by its number.
            if (!Enum.IsDefined(typeof(SpeechMode), mode)
                || mode is SpeechMode.Radio or SpeechMode.Announcement or SpeechMode.Emote)
            {
                mode = SpeechMode.Speak;
            }

            SpeechEvent speechEvent = new()
            {
                Text = text,
                Mode = mode,
                ServerTimestamp = Time.time,
            };

            _serverLog.Append($"[{mode}] [{CommsServerLog.SpeakerLabel(emitter)}] {text}");
            emitter.ServerBroadcastSpeech(speechEvent);
            new LocalLineSent(emitter.Speaker, text, mode).Invoke(this);
        }

        /// <summary>
        /// Server-only: player radio send from an owned LocalSpeechEmitter, whose body must wear a headset for the channel.
        /// </summary>
        public void HandleRadioRequest(LocalSpeechEmitter emitter, string channelId, string text)
        {
            if (!IsServerInitialized || emitter == null || !emitter.CanSpeak)
            {
                return;
            }

            if (!TryNormalizeText(text, out text))
            {
                return;
            }

            text = emitter.ServerImpair(text, MaxMessageLength);

            if (!TryGetChannel(channelId, out CommsChannel channel)
                || channel.Kind != CommsChannelKind.Radio
                || channel.CodeOnlyChannel
                || !channel.AvailableInCompose)
            {
                return;
            }

            Entity entity = emitter.GetComponent<Entity>();
            if (entity == null || !entity.HasMind || entity.Mind.player.Value == null)
            {
                return;
            }

            Player player = entity.Mind.player.Value;
            if (!HeadsetRadio.Carries(entity.gameObject, channel))
            {
                SendOocNoticeTo(player.Owner, HeadsetRadio.RefusalNotice(channel));
                return;
            }

            if (channel.RoleRequiredToUse != ServerRoleTypes.None)
            {
                PermissionSubSystem permissionSystem = SubSystems.Get<PermissionSubSystem>();
                if (permissionSystem == null || !permissionSystem.IsAtLeast(player.Ckey, channel.RoleRequiredToUse))
                {
                    return;
                }
            }

            BroadcastCommsMessage(CommsServerLog.SpeakerLabel(emitter), new CommsMessage
            {
                ChannelId = channel.name,
                Sender = HeadsetRadio.SenderName(entity),
                Text = text,
                Kind = CommsChannelKind.Radio,
            }, player.Ckey);
        }

        /// <summary>
        /// Server-only: station / code announcement (top banner).
        /// Clients always play <see cref="CommsAudioTrackIds.StationAnnounce"/> first, then reveal
        /// the banner; <paramref name="soundId"/> is an optional follow-up clip started with the
        /// banner (e.g. <see cref="CommsAudioTrackIds.StationWelcome"/>). The banner is signed by
        /// <paramref name="sender"/>, unless that is the station itself.
        /// </summary>
        public void SendAnnouncement([NotNull] string text, string soundId = null, string sender = AnnouncementSignature.StationSender)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (!TryNormalizeText(text, out text))
            {
                return;
            }

            CommsChannel channel = _channelSettings != null ? _channelSettings.AnnouncementChannel : null;
            string channelId = channel != null ? channel.name : "StationAlerts";

            BroadcastCommsMessage(new CommsMessage
            {
                ChannelId = channelId,
                Sender = sender,
                Text = text,
                Kind = CommsChannelKind.Announcement,
                SoundId = soundId,
            });
        }

        /// <summary>
        /// Server-only: a station device speaking on a department radio channel, e.g. the cargo console
        /// announcing an order that needs approval on Supply (cargo.md §3). Same feed row as crew radio,
        /// with <paramref name="sender"/> as the speaker. Ignored for an unknown or non-radio channel.
        /// </summary>
        public void SendDeviceRadio(string channelId, string sender, string text)
        {
            if (!IsServerInitialized || !TryNormalizeText(text, out text))
            {
                return;
            }

            if (!TryGetChannel(channelId, out CommsChannel channel) || channel.Kind != CommsChannelKind.Radio)
            {
                return;
            }

            BroadcastCommsMessage(new CommsMessage
            {
                ChannelId = channel.name,
                Sender = string.IsNullOrWhiteSpace(sender) ? "Station" : sender,
                Text = text,
                Kind = CommsChannelKind.Radio,
            });
        }

        /// <summary>
        /// Server-only: a line in one player's HUD feed that nobody else receives (an antagonist briefing).
        /// It uses the radio feed's row with <paramref name="header"/> as its header; the channel id
        /// matches no radio channel, so it is never writable or overheard. <paramref name="soundId"/>, when
        /// given, plays once for that player as the line appears.
        /// </summary>
        public void SendPrivateFeed(NetworkConnection target, string header, string text, string soundId = null)
        {
            if (!IsServerInitialized || target == null || !target.IsActive || !TryNormalizeText(text, out text))
            {
                return;
            }

            InstanceFinder.ServerManager.Broadcast(target, new CommsMessage
            {
                ChannelId = header,
                Sender = "",
                Text = text,
                Kind = CommsChannelKind.Radio,
                SoundId = soundId,
            });
        }

        /// <summary>Server: puts a line nobody sees in the session's chat record, for what is said outside the feed (a PDA message).</summary>
        public void ServerKeepOnRecord(string line)
        {
            if (this.RefuseOnClient()) return;
            _serverLog.Append(line);
        }

        public void NotifyLocalSpeechReceived(Entity speaker, SpeechEvent speechEvent)
        {
            OnLocalSpeechReceived?.Invoke(speaker, speechEvent);
        }

        private void BroadcastCommsMessage(CommsMessage message) => BroadcastCommsMessage(null, message);

        /// <summary>Server: sends <paramref name="message"/> to those who hear its channel. <paramref name="speaker"/> is for the chat record (<see cref="CommsServerLog.Append(CommsMessage, string)"/>).</summary>
        internal void BroadcastCommsMessage(string speaker, CommsMessage message, string ckey = null)
        {
            if (!InstanceFinder.IsServerStarted)
            {
                return;
            }

            _serverLog.Append(message, speaker);
            new CommsLineSent(message, ckey).Invoke(this);

            TryGetChannel(message.ChannelId, out CommsChannel channel);
            HashSet<NetworkConnection> audience = CommsAudience.Of(channel);
            if (audience.Count > 0)
            {
                InstanceFinder.ServerManager.Broadcast(audience, message);
            }
        }

        private void OnServerReceiveCommsMessage(NetworkConnection conn, CommsMessage msg, Channel channel)
        {
            // Clients must not forge global broadcasts — radio goes through LocalSpeechEmitter's ServerRpc, /announce through AnnouncementRequest.
        }

        private void OnServerReceiveAnnouncement(NetworkConnection conn, AnnouncementRequest request, Channel channel) =>
            AnnounceCommand.ServerHandle(this, conn, request.Text);

        private void OnClientReceiveCommsMessage(CommsMessage message, Channel channel)
        {
            OnCommsMessageReceived?.Invoke(message);
        }

        internal static bool TryNormalizeText(string text, out string normalized)
        {
            normalized = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            normalized = text.Replace("\r", string.Empty).Replace("\n", " ").Trim();
            if (normalized.Length == 0)
            {
                return false;
            }

            if (normalized.Length > MaxMessageLength)
            {
                normalized = normalized.Substring(0, MaxMessageLength);
            }

            return true;
        }
    }
}
