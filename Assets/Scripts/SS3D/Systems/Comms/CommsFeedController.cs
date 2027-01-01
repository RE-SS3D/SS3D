using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Comms.UI;
using SS3D.Systems.Inputs;
using SS3D.UI.Shell;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using SS3D.Systems.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Drives the non-diegetic radio feed, announcement banner and action feed on the UiShell HUD layer.
    /// Announcements always play <see cref="CommsAudioTrackIds.StationAnnounce"/> first; when that
    /// ends, the banner reveals and any optional follow-up clip (<see cref="CommsMessage.SoundId"/>,
    /// e.g. welcome.ogg) starts in parallel.
    /// The action feed shows what is done around the player and why something they tried didn't work
    /// (action-messages.md §5); each line also goes in the chat window's log (§6), as each radio line does (comms.md §9).
    /// </summary>
    public sealed class CommsFeedController : SubSystem
    {
        private const string StyleSheetPath = "Assets/Content/Systems/UI/Comms/Feed/CommsFeed.uss";
        private const string RadioIconPath = "Assets/Art/Icons/External/delapouite/radio-tower.svg";
        private const float AnnounceCueVolume = 0.9f;

        [SerializeField] private StyleSheet _styleSheet;
        [SerializeField] private VectorImage _radioIcon;

        private CommsFeedView _view;
        private CommsSubSystem _comms;
        private ActionMessageSubSystem _actionMessages;
        private CancellationTokenSource _actionMessagesWait;
        private readonly ActionFeedModel _actionFeed = new();
        private InputSubSystem _input;
        private bool _attached;
        private AudioSource _announceSource;
        private readonly Queue<(string Title, CommsMessage Message)> _pendingAnnouncements = new();
        private bool _announceSequenceRunning;

        protected override void OnAwake()
        {
            base.OnAwake();

#if UNITY_EDITOR
            EnsureEditorAssets();
#endif
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();

            _comms = SubSystems.Get<CommsSubSystem>();
            if (_comms != null)
            {
                _comms.OnCommsMessageReceived += HandleCommsMessage;
                _comms.StationCueReceived += HandleStationCue;
            }

            // On the same hub prefab, but it may wake after this does.
            _actionMessagesWait = new CancellationTokenSource();
            SubSystems.WhenRegistered<ActionMessageSubSystem>(_actionMessagesWait.Token, BindActionMessages);
        }

        protected override void OnDisabled()
        {
            if (_comms != null)
            {
                _comms.OnCommsMessageReceived -= HandleCommsMessage;
                _comms.StationCueReceived -= HandleStationCue;
                _comms = null;
            }

            _actionMessagesWait?.Cancel();
            _actionMessagesWait?.Dispose();
            _actionMessagesWait = null;
            if (_actionMessages != null)
            {
                _actionMessages.ClientLineReceived -= HandleActionLine;
                _actionMessages.ClientWarningReceived -= ShowNotice;
                _actionMessages = null;
            }

            _actionFeed.Clear();
            StopAllCoroutines();
            _pendingAnnouncements.Clear();
            _announceSequenceRunning = false;
            if (_announceSource != null)
            {
                _announceSource.Stop();
            }

            DetachView();
            base.OnDisabled();
        }

        private void Update()
        {
            if (!EnsureView())
            {
                return;
            }

            // The map editor's tool bar sits where the announcement banner does.
            if (_input == null)
            {
                _input = SubSystems.GetOrNull<InputSubSystem>();
            }

            _view.SetVisible(_input == null || !_input.IsContextPushed(InputContext.MapEditor));
            _actionFeed.Expire(Time.time);
            _view.ShowActions(_actionFeed.Lines);
            _view.Tick();
        }

        /// <summary>
        /// Client: a short plain-text line for this player alone, such as why something they tried didn't work: in the action
        /// feed and the chat window.
        /// </summary>
        public void ShowNotice(string message)
        {
            _actionFeed.Add(message, ActionFeedKind.Refusal, gesture: false, Time.time);
            LogAction(message);
        }

        private void HandleActionLine(ActionLine line)
        {
            _actionFeed.Add(line.Markup, ActionFeedModel.KindOf(line), line.Gesture, Time.time, line.ActorId);
            LogAction(line.Text);
        }

        private void LogAction(string text)
        {
            if (_comms != null)
            {
                _comms.ClientLog.AddAction(text);
            }
        }

        private void BindActionMessages(ActionMessageSubSystem messages)
        {
            _actionMessages = messages;
            _actionMessages.ClientLineReceived += HandleActionLine;
            _actionMessages.ClientWarningReceived += ShowNotice;
        }

        private void HandleCommsMessage(CommsMessage message)
        {
            if (!EnsureView())
            {
                return;
            }

            CommsChannel channel = null;
            _comms?.TryGetChannel(message.ChannelId, out channel);

            if (message.Kind == CommsChannelKind.Announcement
                || (channel != null && channel.Kind == CommsChannelKind.Announcement))
            {
                string title = channel != null ? channel.ResolveAnnouncementTitle() : "ALL-STATION";
                EnqueueAnnouncement(title, message);
                return;
            }

            if (message.Kind != CommsChannelKind.Radio)
            {
                return;
            }

            string header = channel != null
                ? channel.ResolveRadioHeader()
                : message.ChannelId ?? "Radio";
            Color accent = channel != null ? channel.Color : new Color(0.37f, 0.53f, 0.7f);
            _view.PushRadio(header, message.Sender, message.Text, accent);
            _comms?.ClientLog.AddOwn(HeardLines.Radio(message, header, channel));
            PlayAnnounceCue(message.SoundId);
        }

        /// <summary>A station cue plays at once on the announcement source, with no banner.</summary>
        private void HandleStationCue(string soundId) => PlayAnnounceCue(soundId);

        private void EnqueueAnnouncement(string title, CommsMessage message)
        {
            _pendingAnnouncements.Enqueue((title, message));
            if (!_announceSequenceRunning)
            {
                StartCoroutine(PlayAnnouncementSequence());
            }
        }

        private IEnumerator PlayAnnouncementSequence()
        {
            _announceSequenceRunning = true;

            while (_pendingAnnouncements.Count > 0)
            {
                (string title, CommsMessage message) = _pendingAnnouncements.Dequeue();
                string followUpSoundId = message.SoundId ?? string.Empty;

                float delay = PlayAnnounceCue(CommsAudioTrackIds.StationAnnounce);
                if (delay > 0f)
                {
                    yield return new WaitForSeconds(delay);
                }

                // Reveal + optional follow-up (welcome.ogg) start together after the announce chime.
                if (!string.IsNullOrEmpty(followUpSoundId)
                    && followUpSoundId != CommsAudioTrackIds.StationAnnounce)
                {
                    PlayAnnounceCue(followUpSoundId);
                }

                if (_view != null)
                {
                    _view.ShowAnnouncement(title, message.Text, AnnouncementSignature.SignerOf(message), message.SenderJob,
                        message.SenderDepartment);
                }
            }

            _announceSequenceRunning = false;
        }

        /// <summary>
        /// Plays the given announcement chime; returns clip length in seconds (0 if unavailable).
        /// </summary>
        private float PlayAnnounceCue(string soundId)
        {
            if (string.IsNullOrEmpty(soundId)
                || !Assets.TryGet(AssetDatabases.Sounds, soundId, out AudioClip clip)
                || clip == null)
            {
                return 0f;
            }

            EnsureAnnounceSource();
            _announceSource.PlayOneShot(clip, AnnounceCueVolume);
            return Mathf.Max(0.01f, clip.length);
        }

        private void EnsureAnnounceSource()
        {
            if (_announceSource != null)
            {
                return;
            }

            GameObject host = new("StationAnnounceSource");
            host.transform.SetParent(Transform, false);
            _announceSource = host.AddComponent<AudioSource>();
            _announceSource.playOnAwake = false;
            _announceSource.loop = false;
            _announceSource.spatialBlend = 0f; // Non-diegetic UI chime — not positional.
            _announceSource.volume = 1f;
            // Non-diegetic cue heard by this player only, like the alert ding: Personal, not SFX.
            _announceSource.outputAudioMixerGroup = MainAudioMixer.FindGroup(MainAudioMixer.PersonalGroup);
        }

        private bool EnsureView()
        {
            if (_attached && _view != null)
            {
                return true;
            }

            if (!SubSystems.TryGet(out UiShellSubSystem uiShell)
                || !uiShell.TryGetLayer(UiLayer.Hud, out VisualElement layerRoot))
            {
                return false;
            }

            InputInterface.RegisterDocument(uiShell.Document);

            _view = new CommsFeedView(_styleSheet, _radioIcon);
            _view.Attach(layerRoot);
            _attached = true;
            return true;
        }

        private void DetachView()
        {
            _view?.Detach();
            _view = null;
            _attached = false;
        }

#if UNITY_EDITOR
        private void EnsureEditorAssets()
        {
            if (_styleSheet == null)
            {
                _styleSheet = UnityEditor.AssetDatabase.LoadAssetAtPath<StyleSheet>(StyleSheetPath);
            }

            if (_radioIcon == null)
            {
                _radioIcon = UnityEditor.AssetDatabase.LoadAssetAtPath<VectorImage>(RadioIconPath);
            }
        }
#endif
    }
}
