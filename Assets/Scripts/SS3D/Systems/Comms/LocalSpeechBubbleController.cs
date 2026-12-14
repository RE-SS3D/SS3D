using Coimbra.Services.Events;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Comms.UI;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Events;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inputs;
using SS3D.UI.Shell;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Drives the local speech subtitle overlay and T-compose draft on the UiShell Overlay layer
    /// (same attachment pattern as radial / armed — never share MachineInterfaceHost's hub UIDocument).
    /// </summary>
    public sealed class LocalSpeechBubbleController : Actor
    {
        [SerializeField] private StyleSheet _bubbleStyleSheet;
        [SerializeField] private LocalSpeechConfig _config;

        private readonly Dictionary<Entity, List<ActiveSpeech>> _activeSpeeches = new();
        private readonly List<Entity> _shownSpeakers = new();
        private readonly List<Entity> _staleSpeakers = new();
        private readonly Dictionary<Entity, int> _speakerTiers = new();
        private readonly InputTextEntryScope _composeEntry = new(InputContext.TextEntry);

        private LocalSpeechBubbleView _view;
        private VisualElement _layerHost;
        private LocalSpeechListener _listener;
        private CrowdCapRanker _ranker;
        private Entity _localViewer;
        private CommsSubSystem _commsSubSystem;
        private ActionMessageSubSystem _actionMessages;
        private InputSubSystem _inputSubSystem;
        private float _nextRerankTime;
        private int _overflowCount;
        private bool _overlayReady;
        private bool _isComposing;
        private SpeechMode _composeMode = SpeechMode.Speak;
        private int _lastTabCycleFrame = -1;
        private bool _tabHeld;
        private readonly ComposeTargets _composeTargets = new();
        private readonly LocalSpeechSpeakerLooks _speakerLooks = new();
        private readonly TypingReporter _typingReporter = new();
        private TypingBubbles _typingBubbles;
        private Func<string, CommsChannel> _radioWord;

        /// <summary>Set while voice typing: how loud the voice is, or <see cref="VoiceTypingChip.Thinking"/>.</summary>
        public float? VoiceLevel { get; set; }

        protected override void OnAwake()
        {
            base.OnAwake();

#if UNITY_EDITOR
            EnsureEditorAssets();
#endif

            _listener = new LocalSpeechListener(_config);
            _ranker = new CrowdCapRanker();
            _typingBubbles = new TypingBubbles(_config, _speakerLooks);
            _radioWord = ResolveRadioWord;

            AddHandle(LocalPlayerObjectChanged.AddListener(HandlePlayerObjectChanged));
            Cysharp.Threading.Tasks.PlayerLoopHelper.AddAction(
                Cysharp.Threading.Tasks.PlayerLoopTiming.PostLateUpdate, new BubbleLayout(this));
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<LocalSpeechBubbleController>.Register(this);

            _commsSubSystem = SubSystems.Get<CommsSubSystem>();
            if (_commsSubSystem != null)
            {
                _commsSubSystem.OnLocalSpeechReceived += HandleSpeechReceived;
                _commsSubSystem.OocMessageReceived += HandleDeadChatLine;
            }

            _inputSubSystem = SubSystems.Get<InputSubSystem>();
            if (_inputSubSystem != null)
            {
                _inputSubSystem.OpenLocalSpeechCompose.performed += HandleOpenCompose;
                _inputSubSystem.TalkOoc.performed += HandleTalkOoc;
            }

            EnsureOverlay();
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            SceneRegistry<LocalSpeechBubbleController>.Unregister(this);

            if (_commsSubSystem != null)
            {
                _commsSubSystem.OnLocalSpeechReceived -= HandleSpeechReceived;
                _commsSubSystem.OocMessageReceived -= HandleDeadChatLine;
            }

            if (_inputSubSystem != null)
            {
                _inputSubSystem.OpenLocalSpeechCompose.performed -= HandleOpenCompose;
                _inputSubSystem.TalkOoc.performed -= HandleTalkOoc;
            }

            if (_actionMessages != null)
            {
                _actionMessages.ClientLineReceived -= HandleActionLine;
                _actionMessages = null;
            }

            EndCompose(clearText: true);
            TearDownOverlay();
        }

        protected override void OnDestroyed()
        {
            EndCompose(clearText: true);
            TearDownOverlay();
            base.OnDestroyed();
        }

        private void HandlePlayerObjectChanged(ref EventContext context, in LocalPlayerObjectChanged e)
        {
            _localViewer = e.PlayerHasObject ? e.PlayerObject.GetComponent<Entity>() : null;
            if (_localViewer == null)
            {
                EndCompose(clearText: true);
            }
        }

        private void HandleOpenCompose(InputAction.CallbackContext context)
        {
            if (!context.performed || _isComposing)
            {
                return;
            }

            BeginCompose(null);
        }

        /// <summary>The "talk OOC" key: the compose box opens already on OOC (comms.md §7).</summary>
        private void HandleTalkOoc(InputAction.CallbackContext context)
        {
            if (!context.performed || _isComposing)
            {
                return;
            }

            BeginCompose(OocChannel.Ooc);
        }

        /// <summary>
        /// "Click to reply" on a direct message (comms.md §7): opens compose on admin help to the admins, or, with
        /// <paramref name="toCkey"/>, an admin's /pm to that player.
        /// </summary>
        public void BeginReply(string toCkey)
        {
            if (!_isComposing)
            {
                BeginCompose(OocChannel.Help);
            }

            if (!_isComposing || _view?.DraftField == null)
            {
                return;
            }

            _composeTargets.Select(OocChannel.Help);
            string prefix = string.IsNullOrEmpty(toCkey) ? string.Empty : $"/pm {toCkey} ";
            _view.DraftField.value = prefix;
            _view.FocusDraft();
            _view.DraftField.SelectRange(prefix.Length, prefix.Length);
        }

        /// <summary>Voice typing: opens compose with <paramref name="draft"/> in it to check first, or sends it right away.</summary>
        public void ComposeWith(string draft, bool send)
        {
            if (!_isComposing) OpenCompose();
            if (send) CommitCompose(draft);
            else _view?.FillDraft(draft);
        }

        /// <summary>Voice typing starts: the line goes to local speech unless <see cref="CycleVoiceChannel"/> picks another.</summary>
        public void BeginVoice()
        {
            RebuildComposeTargets();
            _composeTargets.Select(null);
        }

        public void CycleVoiceChannel(int delta) => CycleComposeChannel(delta);

        private void BeginCompose(OocChannel? startOn)
        {
            RebuildComposeTargets();
            _composeTargets.Select(startOn);
            OpenCompose();
        }

        /// <summary>Opens compose on the channel already picked.</summary>
        private void OpenCompose()
        {
            if (_localViewer == null)
            {
                return;
            }

            if (!EnsureOverlay() || _view?.DraftField == null)
            {
                return;
            }

            _isComposing = true;
            _composeMode = SpeechMode.Speak;
            _tabHeld = false;
            _composeEntry.Enter();
            _view.SetRetainDraftFocus(true);
            _view.DraftField.value = string.Empty;
            // Enter/Escape via UITK; Tab is polled from Keyboard in LateUpdate because UITK
            // focus navigation swallows Tab before InputActions / field KeyDown see it.
            _view.DraftField.RegisterCallback<KeyDownEvent>(HandleDraftKeyDown, TrickleDown.TrickleDown);
            _view.DraftField.RegisterCallback<NavigationMoveEvent>(HandleDraftNavigationMove, TrickleDown.TrickleDown);
            if (_layerHost != null)
            {
                _layerHost.RegisterCallback<KeyDownEvent>(HandleDraftKeyDown, TrickleDown.TrickleDown);
                _layerHost.RegisterCallback<NavigationMoveEvent>(HandleDraftNavigationMove, TrickleDown.TrickleDown);
            }

            RenderFrame(); // Show the draft now: FocusDraft's deferred focus runs before BubbleLayout and skips a hidden draft.
            _view.FocusDraft();
        }

        private void RebuildComposeTargets()
        {
            CommsSubSystem comms = _commsSubSystem != null ? _commsSubSystem : SubSystems.Get<CommsSubSystem>();
            bool canSpeak = _localViewer != null && _localViewer.TryGetComponent(out LocalSpeechEmitter _);
            bool ghost = _localViewer != null && _localViewer.TryGetComponent(out HumanoidGhostController _);
            _composeTargets.Rebuild(canSpeak, ghost, LocalChatRole.IsAdmin(),
                comms != null ? comms.GetWritableRadioChannels() : null);
        }

        private CommsChannel ResolveRadioWord(string token)
        {
            CommsSubSystem comms = _commsSubSystem != null ? _commsSubSystem : SubSystems.Get<CommsSubSystem>();
            return comms != null && comms.TryResolveComposePrefix(token, out CommsChannel channel) ? channel : null;
        }

        /// <summary>The draft's frame shows where the line will go: the same route the send takes.</summary>
        private void ResolveComposeDraftChrome(out SpeechMode mode, out string channelHeader, out bool isAnnouncement,
            out OocChannel? ooc, out string oocHeader)
        {
            ComposeRoute route = _composeTargets.Route(_view?.DraftField?.value, _radioWord);
            ooc = route.Ooc;
            oocHeader = string.IsNullOrEmpty(route.Target) ? null : "PM " + route.Target;
            isAnnouncement = route.Radio != null && route.Radio.Kind == CommsChannelKind.Announcement;
            mode = isAnnouncement ? SpeechMode.Announcement
                : ooc.HasValue || route.Radio != null ? SpeechMode.Speak
                : _composeMode;
            channelHeader = route.Radio == null ? null
                : isAnnouncement ? route.Radio.ResolveAnnouncementTitle()
                : route.Radio.ResolveRadioHeader();
        }

        private void CycleComposeChannel(int delta)
        {
            // Rebuild in case channel settings recovered after compose opened with an empty list.
            if (!_composeTargets.HasRadios)
            {
                RebuildComposeTargets();
            }

            // Debounce: Keyboard poll + UITK NavigationMove can both fire in one frame.
            if (_composeTargets.Count <= 1 || _lastTabCycleFrame == Time.frameCount)
            {
                return;
            }

            _lastTabCycleFrame = Time.frameCount;
            _composeTargets.Cycle(delta);
        }

        private void CommitCompose(string spoken = null)
        {
            if (!_isComposing || _view?.DraftField == null)
            {
                return;
            }

            string text = (spoken ?? _view.DraftField.value)?.Replace("\r", string.Empty).Replace("\n", " ").Trim()
                ?? string.Empty;

            if (string.IsNullOrEmpty(text))
            {
                EndCompose(clearText: true);
                return;
            }

            CommsSubSystem comms = _commsSubSystem != null ? _commsSubSystem : SubSystems.Get<CommsSubSystem>();
            // /bug is a chat command handled with OOC, never spoken aloud.
            if (comms != null && BugCommand.TryParse(text, out _))
            {
                comms.SendOoc(OocChannel.Ooc, text);
                EndCompose(clearText: true);
                return;
            }

            // The route the draft's frame showed; the server checks who may use which channel.
            ComposeRoute route = _composeTargets.Route(text, _radioWord);
            string body = route.Body.Trim();
            if (route.Ooc.HasValue)
            {
                if (comms != null && body.Length > 0)
                {
                    comms.SendOoc(route.Ooc.Value, body, route.Target);
                }
            }
            else if (body.Length > 0 && _localViewer != null && _localViewer.TryGetComponent(out LocalSpeechEmitter emitter))
            {
                if (route.Radio == null)
                {
                    // Spoken lines aren't sent by a key press: a Shift held for something else mustn't whisper them.
                    emitter.CmdSpeak(body, spoken != null ? SpeechMode.Speak : ComposeKeys.Mode());
                }
                else if (route.Radio.Kind == CommsChannelKind.Announcement)
                {
                    emitter.CmdSendAnnouncement(body);
                }
                else
                {
                    emitter.CmdSendRadio(route.Radio.name, body);
                }
            }

            EndCompose(clearText: true);
        }

        private void EndCompose(bool clearText)
        {
            if (_view != null)
            {
                _view.SetRetainDraftFocus(false);
            }

            if (_view?.DraftField != null)
            {
                _view.DraftField.UnregisterCallback<KeyDownEvent>(HandleDraftKeyDown, TrickleDown.TrickleDown);
                _view.DraftField.UnregisterCallback<NavigationMoveEvent>(HandleDraftNavigationMove, TrickleDown.TrickleDown);
                if (clearText)
                {
                    _view.DraftField.value = string.Empty;
                }
            }

            if (_layerHost != null)
            {
                _layerHost.UnregisterCallback<KeyDownEvent>(HandleDraftKeyDown, TrickleDown.TrickleDown);
                _layerHost.UnregisterCallback<NavigationMoveEvent>(HandleDraftNavigationMove, TrickleDown.TrickleDown);
            }

            _view?.HideDraft();
            _composeEntry.Exit();
            _isComposing = false;
            _composeMode = SpeechMode.Speak;
            _composeTargets.Reset();
            _tabHeld = false;
        }

        private void HandleDraftNavigationMove(NavigationMoveEvent evt)
        {
            if (!_isComposing)
            {
                return;
            }

            // UITK routes Tab / Shift+Tab as focus navigation, not always as KeyDownEvent.
            if (evt.direction == NavigationMoveEvent.Direction.Next)
            {
                ComposeKeys.Suppress(evt);
                CycleComposeChannel(1);
                return;
            }

            if (evt.direction == NavigationMoveEvent.Direction.Previous)
            {
                ComposeKeys.Suppress(evt);
                CycleComposeChannel(-1);
            }
        }

        private void HandleDraftKeyDown(KeyDownEvent evt)
        {
            if (!_isComposing)
            {
                return;
            }

            if (evt.keyCode == KeyCode.Tab || evt.character == '\t')
            {
                ComposeKeys.Suppress(evt);
                bool reverse = evt.shiftKey
                    || (Keyboard.current != null
                        && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed));
                CycleComposeChannel(reverse ? -1 : 1);
                return;
            }

            bool isSubmit = evt.keyCode is KeyCode.Return or KeyCode.KeypadEnter
                || evt.character is '\n' or '\r';
            if (isSubmit)
            {
                ComposeKeys.Suppress(evt);
                CommitCompose();
                return;
            }

            if (evt.keyCode == KeyCode.Escape)
            {
                ComposeKeys.Suppress(evt);
                EndCompose(clearText: true);
            }
        }

        private void HandleSpeechReceived(Entity speaker, SpeechEvent speechEvent)
        {
            if (speaker == null)
            {
                return;
            }

            float now = Time.time;
            float duration = _config.GetFadeDuration(speechEvent.Text.Length);
            bool landed = _typingBubbles.Land(speaker);
            if (landed)
            {
                _nextRerankTime = 0f; // Show the line at once, where the dots were.
            }

            if (!_activeSpeeches.TryGetValue(speaker, out List<ActiveSpeech> stack))
            {
                stack = new List<ActiveSpeech>(_config.MaxStackedMessagesPerSpeaker);
                _activeSpeeches[speaker] = stack;
            }

            AudibilityTier heard = LocalSpeechListener.Settle(_listener.ComputeTier(_localViewer, speaker), ListenerHearingCap());
            stack.Add(new ActiveSpeech
            {
                Text = speechEvent.Text,
                Mode = speechEvent.Mode,
                StartTime = now,
                ExpiryTime = now + duration,
                GarbleSeed = speaker.GetInstanceID() ^ speechEvent.ServerTimestamp.GetHashCode(),
                CurrentTier = AudibilityTier.Inaudible,
                HeardTier = heard,
                FromDots = landed,
            });

            int maxStack = Mathf.Max(1, _config.MaxStackedMessagesPerSpeaker);
            while (stack.Count > maxStack)
            {
                stack.RemoveAt(0);
            }
        }

        /// <summary>
        /// A dead chat line also floats over the ghost that said it (comms.md §7). Only dead chat readers get the line, and
        /// only ghosts see ghosts, so the living never see it.
        /// </summary>
        private void HandleDeadChatLine(OocChatMessage message)
        {
            if (message.Channel != OocChannel.Dead || message.Replay || message.SpeakerObjectId < 0
                || string.IsNullOrEmpty(message.Text) || !InstanceFinder.IsClientStarted
                || !InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(message.SpeakerObjectId, out NetworkObject nob)
                || nob == null || !nob.TryGetComponent(out Entity ghost))
            {
                return;
            }

            if (!_activeSpeeches.TryGetValue(ghost, out List<ActiveSpeech> stack))
            {
                stack = new List<ActiveSpeech>(_config.MaxStackedMessagesPerSpeaker);
                _activeSpeeches[ghost] = stack;
            }

            float now = Time.time;
            stack.Add(new ActiveSpeech
            {
                Text = message.Text,
                Mode = SpeechMode.Speak,
                StartTime = now,
                ExpiryTime = now + _config.GetFadeDuration(message.Text.Length),
                CurrentTier = AudibilityTier.Clear,
                HeardTier = AudibilityTier.Clear,
                Dead = true,
            });

            while (stack.Count > Mathf.Max(1, _config.MaxStackedMessagesPerSpeaker))
            {
                stack.RemoveAt(0);
            }

            _nextRerankTime = 0f;
        }

        /// <summary>
        /// An action line is a chip on the actor in the speech stack (one crowd cap, action-messages.md
        /// §5). A line about you with no actor sits on your own head.
        /// </summary>
        private void HandleActionLine(ActionLine line)
        {
            Entity anchor = line.Actor != null ? line.Actor : line.AimedAtViewer ? _localViewer : null;

            if (anchor == null || string.IsNullOrEmpty(line.Text))
            {
                return;
            }

            if (!_activeSpeeches.TryGetValue(anchor, out List<ActiveSpeech> stack))
            {
                stack = new List<ActiveSpeech>(_config.MaxStackedMessagesPerSpeaker);
                _activeSpeeches[anchor] = stack;
            }

            float now = Time.time;
            int tier = line.Hostile && line.AimedAtViewer ? CrowdCapRanker.HostileActionTier
                : line.AimedAtViewer ? CrowdCapRanker.ActionOnViewerTier
                : CrowdCapRanker.RoutineActionTier;
            stack.Add(new ActiveSpeech
            {
                Text = line.Text,
                Mode = SpeechMode.Action,
                StartTime = now,
                ExpiryTime = now + _config.ActionFadeDuration,
                CurrentTier = AudibilityTier.Clear,
                Tier = tier,
                Gesture = line.Gesture,
            });

            while (stack.Count > Mathf.Max(1, _config.MaxStackedMessagesPerSpeaker))
            {
                stack.RemoveAt(0);
            }

            _nextRerankTime = 0f;
        }

        private void TryBindActionMessages()
        {
            if (_actionMessages != null || !SubSystems.TryGet(out ActionMessageSubSystem actions))
            {
                return;
            }

            _actionMessages = actions;
            _actionMessages.ClientLineReceived += HandleActionLine;
        }

        private void Update()
        {
            TryBindActionMessages();
            if (_isComposing)
            {
                _composeMode = ComposeKeys.Mode();
            }

            _typingReporter.Update(_localViewer, _isComposing ? _view?.DraftField?.value ?? string.Empty : null, VoiceLevel,
                _composeTargets, _radioWord, Time.time);
            if (_activeSpeeches.Count == 0)
            {
                _shownSpeakers.Clear();
                _overflowCount = 0;
            }

            // The chips are laid out later in the frame, by BubbleLayout.
            if (_localViewer == null || (_activeSpeeches.Count == 0 && !_isComposing))
            {
                return;
            }

            RemoveExpiredEntries();

            if (Time.time >= _nextRerankTime)
            {
                RecomputeVisibleSet();
                _nextRerankTime = Time.time + _config.RerankIntervalSeconds;
            }
        }

        /// <summary>
        /// Lays the chips out at the start of PostLateUpdate each frame: after the owner's root is drawn (PreLateUpdate)
        /// and the camera and body move (LateUpdate), before UI Toolkit repaints. Laid out in Update, a chip read a head
        /// still at the tick's stepped pose and last frame's camera, so it shook along the walk.
        /// </summary>
        private sealed class BubbleLayout : Cysharp.Threading.Tasks.IPlayerLoopItem
        {
            private readonly LocalSpeechBubbleController _controller;

            public BubbleLayout(LocalSpeechBubbleController controller) => _controller = controller;

            public bool MoveNext()
            {
                if (_controller == null)
                {
                    return false;
                }

                try
                {
                    if (_controller.isActiveAndEnabled)
                    {
                        _controller.RenderFrame();
                    }
                }
                catch (Exception exception)
                {
                    // UniTask drops an item that throws: log it and keep laying out.
                    Debug.LogException(exception, _controller);
                }

                return true;
            }
        }

        /// <summary>
        /// Tab must be read from the Keyboard device after UITK has processed the frame.
        /// Focused TextFields swallow Tab as focus navigation; InputActions stay silent too.
        /// </summary>
        private void LateUpdate()
        {
            if (!_isComposing)
            {
                _tabHeld = false;
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                _tabHeld = false;
                return;
            }

            bool tabDown = keyboard.tabKey.isPressed;
            if (tabDown && !_tabHeld)
            {
                bool reverse = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                CycleComposeChannel(reverse ? -1 : 1);
            }

            _tabHeld = tabDown;
        }

        private void RemoveExpiredEntries()
        {
            _staleSpeakers.Clear();
            float now = Time.time;

            foreach (KeyValuePair<Entity, List<ActiveSpeech>> pair in _activeSpeeches)
            {
                if (pair.Key == null)
                {
                    _staleSpeakers.Add(pair.Key);
                    continue;
                }

                List<ActiveSpeech> stack = pair.Value;
                for (int i = stack.Count - 1; i >= 0; i--)
                {
                    if (now >= stack[i].ExpiryTime)
                    {
                        stack.RemoveAt(i);
                    }
                }

                if (stack.Count == 0)
                {
                    _staleSpeakers.Add(pair.Key);
                }
            }

            foreach (Entity speaker in _staleSpeakers)
            {
                _activeSpeeches.Remove(speaker);
            }
        }

        private AudibilityTier ListenerHearingCap()
        {
            return _localViewer != null && _localViewer.TryGetComponent(out HumanHealthController health)
                ? LocalSpeechListener.HearingCap(health.Snapshot)
                : AudibilityTier.Clear;
        }

        private void RecomputeVisibleSet()
        {
            List<Entity> audibleSpeakers = new(_activeSpeeches.Count);

            foreach (KeyValuePair<Entity, List<ActiveSpeech>> pair in _activeSpeeches)
            {
                Entity speaker = pair.Key;
                if (speaker == null)
                {
                    continue;
                }

                AudibilityTier tier = _listener.ComputeTier(_localViewer, speaker);
                List<ActiveSpeech> stack = pair.Value;

                bool shown = false;
                int speakerTier = int.MaxValue;
                for (int i = 0; i < stack.Count; i++)
                {
                    ActiveSpeech entry = stack[i];
                    if (entry.Mode == SpeechMode.Action)
                    {
                        // Already filtered by who could perceive it; never garbled by distance.
                        shown = true;
                        speakerTier = Mathf.Min(speakerTier, entry.Tier);
                        continue;
                    }

                    if (entry.Dead)
                    {
                        // Dead chat isn't positional: whoever got the line sees it.
                        shown = true;
                        speakerTier = CrowdCapRanker.SpeechTier;
                        continue;
                    }

                    entry.CurrentTier = LocalSpeechListener.Settle(entry.HeardTier, tier);
                    stack[i] = entry;
                    if (entry.CurrentTier != AudibilityTier.Inaudible)
                    {
                        shown = true;
                        speakerTier = CrowdCapRanker.SpeechTier;
                    }
                }

                if (shown)
                {
                    audibleSpeakers.Add(speaker);
                    _speakerTiers[speaker] = speakerTier;
                }
            }

            CrowdCapRanker.Result result = _ranker.Rank(_localViewer, audibleSpeakers, _config.MaxVisibleBubbles,
                speaker => _speakerTiers.TryGetValue(speaker, out int t) ? t : CrowdCapRanker.SpeechTier);
            _speakerTiers.Clear();

            _shownSpeakers.Clear();
            _shownSpeakers.AddRange(result.Shown);
            _overflowCount = result.OverflowCount;
        }

        private void RenderFrame()
        {
            if (!EnsureOverlay())
            {
                return;
            }

            Camera camera = Camera.main;
            int shownCount = 0;
            float now = Time.time;
            // Every chip is placed in the overlay's panel units, never in raw camera pixels (LocalSpeechAnchor).
            Vector2? localDraftPoint = LocalSpeechAnchor.TryGetHostPoint(camera, _localViewer, _layerHost, out Vector2 localPoint)
                ? localPoint
                : null;
            _typingBubbles.Render(_layerHost, camera, _localViewer, _shownSpeakers, now);

            if (camera != null)
            {
                for (int i = 0; i < _shownSpeakers.Count; i++)
                {
                    Entity speaker = _shownSpeakers[i];
                    if (speaker == null || !_activeSpeeches.TryGetValue(speaker, out List<ActiveSpeech> stack)
                        || !LocalSpeechAnchor.TryGetHostPoint(camera, speaker, _layerHost, out Vector2 headPoint))
                    {
                        continue;
                    }

                    string speakerName = LocalSpeechChipText.ResolveSpeakerName(speaker);
                    // The department of the job on the ID they show colours the chip; their ID's name opens an action line.
                    Department speakerDepartment = _speakerLooks.DepartmentOf(speaker, now);
                    string actorName = _speakerLooks.PresentedNameOf(speaker, now);

                    // While the local player is drafting, reserve the head slot so existing
                    // lines lift the same way they will after commit — nothing jumps.
                    int stackBias = (_isComposing || VoiceLevel.HasValue) && speaker == _localViewer ? 1 : 0;

                    // Someone else's lines lift above their typing dots, but keep their name and strength.
                    float dotsLift = _typingBubbles.LiftOf(speaker);

                    // Newest nearest the head; older lines stack upward with per-line drift.
                    for (int fromNewest = 0; fromNewest < stack.Count; fromNewest++)
                    {
                        int index = stack.Count - 1 - fromNewest;
                        ActiveSpeech entry = stack[index];
                        bool isNewest = fromNewest == 0 && stackBias == 0;
                        int visualAge = fromNewest + stackBias;

                        string displayText = LocalSpeechChipText.FormatDisplayText(entry.Text, entry.Mode, entry.GarbleSeed, entry.CurrentTier, speakerName, isNewest);
                        float age = now - entry.StartTime;
                        float drift = age * _config.DriftPixelsPerSecond;
                        float stackLift = (visualAge + dotsLift) * _config.StackSpacingPixels;
                        float opacity = LocalSpeechChipText.ComputeFadeOpacity(entry.ExpiryTime) * LocalSpeechChipText.StackOpacity(visualAge);
                        string nameForChip = LocalSpeechChipText.ResolveNameLabel(entry.Mode, speakerName, isNewest);

                        _view.ShowBubble(
                            shownCount,
                            headPoint.x,
                            headPoint.y + stackLift + drift,
                            nameForChip,
                            displayText,
                            entry.Mode,
                            entry.CurrentTier,
                            opacity,
                            visualAge,
                            speakerDepartment,
                            actorName,
                            entry.Gesture,
                            entry.Gesture && _config != null ? _config.PointIcon : null,
                            entry.FromDots ? TypingBubbles.Landed(age) : 1f);
                        shownCount++;
                    }
                }
            }

            _view.HideBubblesFrom(shownCount);
            _view.ShowVoice(localDraftPoint, _isComposing ? null : VoiceLevel, _composeTargets.CurrentOoc, _composeTargets.CurrentRadio);

            if (_isComposing && localDraftPoint.HasValue)
            {
                ResolveComposeDraftChrome(out SpeechMode draftMode, out string channelHeader, out bool isAnnouncement,
                    out OocChannel? draftOoc, out string draftOocHeader);
                _view.ShowDraft(
                    localDraftPoint.Value.x,
                    localDraftPoint.Value.y,
                    speakerName: null,
                    draftMode,
                    channelHeader,
                    isAnnouncement,
                    draftOoc,
                    draftOocHeader);
            }
            else if (!_isComposing)
            {
                _view.HideDraft();
            }

            if (_overflowCount > 0)
            {
                _view.ShowOverflowChip(_overflowCount);
            }
            else
            {
                _view.HideOverflowChip();
            }
        }

        private bool EnsureOverlay()
        {
            if (_overlayReady && _view != null && _layerHost != null && _layerHost.panel != null)
            {
                return true;
            }

            if (!SubSystems.TryGet(out UiShellSubSystem uiShell)
                || !uiShell.TryGetLayer(UiLayer.Overlay, out VisualElement layerRoot)
                || layerRoot.panel == null)
            {
                return false;
            }

            // Shared shell document — register is idempotent; do not unregister on teardown
            // (same rule as RadialInteractionSubSystem).
            InputInterface.RegisterDocument(uiShell.Document);

            TearDownOverlay();

            _layerHost = new VisualElement { name = "local-speech-overlay" };
            _layerHost.pickingMode = PickingMode.Ignore;
            _layerHost.style.position = UnityEngine.UIElements.Position.Absolute;
            _layerHost.style.left = 0;
            _layerHost.style.top = 0;
            _layerHost.style.right = 0;
            _layerHost.style.bottom = 0;
            layerRoot.Add(_layerHost);

            _view = new LocalSpeechBubbleView(_bubbleStyleSheet);
            _view.Attach(_layerHost);
            _overlayReady = true;
            return true;
        }

        private void TearDownOverlay()
        {
            _view?.Detach();
            _view = null;
            _layerHost?.RemoveFromHierarchy();
            _layerHost = null;
            _overlayReady = false;
        }

#if UNITY_EDITOR
        private void EnsureEditorAssets()
        {
            if (_bubbleStyleSheet == null)
            {
                _bubbleStyleSheet = UnityEditor.AssetDatabase.LoadAssetAtPath<StyleSheet>(
                    "Assets/Content/Systems/UI/Comms/LocalSpeechBubbles/LocalSpeechBubble.uss");
            }

            if (_config == null)
            {
                _config = UnityEditor.AssetDatabase.LoadAssetAtPath<LocalSpeechConfig>(
                    "Assets/Content/Systems/UI/Comms/LocalSpeechBubbles/LocalSpeechConfig.asset");
            }
        }
#endif
    }
}
