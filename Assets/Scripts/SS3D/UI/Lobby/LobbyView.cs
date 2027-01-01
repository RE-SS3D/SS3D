using System;
using System.Collections.Generic;
using SS3D.Data.Persistence;
using SS3D.Systems.Comms;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inputs;
using SS3D.Systems.Rounds;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// The lobby shell (lobby.md §8, lobby effort Phase 4): the sidebar with the round state, the selected character,
    /// Ready / Join, Observe, the music row and the exits; the header strip; and the tabs Server Info, Chat, Players,
    /// Settings, Last Round and, for admins, Server Settings. Built from <c>Lobby.uxml</c>; it is also the in-round Escape
    /// menu. <see cref="LobbyUiSubSystem"/> supplies every snapshot and acts on every event.
    /// </summary>
    /// <remarks>
    /// The look is the UI bible's layout B (the character stage): a narrow sidebar, the selected character large in the
    /// middle, the panel narrow on the right; Settings, Last Round and Server Settings widen the panel over the stage.
    /// The root is laid out at the bible's 1200 × 675 and scaled to the screen (<see cref="UiReferenceScale"/>).
    /// </remarks>
    public sealed class LobbyView : IUiSurface
    {
        public const string TabServerInfo = "server-info";
        public const string TabChat = "chat";
        public const string TabPlayers = "players";
        public const string TabSettings = "settings";
        public const string TabLastRound = "last-round";
        public const string TabServerSettings = "server-settings";

        private const long QuitArmMilliseconds = 3000;

        /// <summary>Half a breath of the stage's floor glow (Lobby.uss eases over the same 1.8 s).</summary>
        private const long FloorBreathMilliseconds = 1800;

        /// <summary>Half a pulse of Ready while a countdown runs (Lobby.uss: lobby__ready--pulsing, 0.7 s).</summary>
        private const long ReadyPulseMilliseconds = 700;

        /// <summary>How long the round card holds its flash before easing back (Lobby.uss: .lobby__round.ui-flash).</summary>
        private const long RoundFlashMilliseconds = 220;

        private static readonly string[] TabOrder = { TabServerInfo, TabChat, TabPlayers, TabSettings, TabLastRound, TabServerSettings };

        /// <summary>Tabs that need the room: the panel widens over the character stage while one is open.</summary>
        private static readonly string[] WideTabs = { TabSettings, TabLastRound, TabServerSettings };

        private readonly LobbyAssetCatalog _catalog;
        private readonly InputTextEntryScope _textEntry = new();
        private readonly Dictionary<string, Button> _tabs = new();

        private VisualElement _root;
        private VisualElement _tabContent;
        private LobbyServerInfoView _serverInfo;
        private LobbyChatView _chat;
        private LobbyPlayersView _players;
        private LobbyServerSettingsView _serverSettings;
        private LobbyLastRoundView _lastRound;
        private LobbyMapStopPrompt _mapStop;
        private LobbyAiNotice _aiNotice;
        private LobbyVoiceDownload _voiceDownload;
        private LobbyJoinPicker _join;
        private VisualElement _settingsHost;

        private VisualElement _main;
        private VisualElement _stage;
        private VisualElement _stagePlate;
        private VisualElement _stageFloor;
        private IVisualElementScheduledItem _floorBreath;
        private VisualElement _switchChevron;
        private bool _figurePressed;
        private float _figureDragged;
        private bool _figureWasDragged;
        private Action _unfit;
        private LobbyScaler _scaler;
        private VisualElement _roundSection;
        private VisualElement _roundDot;
        private Label _roundStatus;
        private Label _roundCaption;
        private VisualElement _timerWrap;
        private Label _timer;
        private VisualElement _roundNote;
        private Label _roundNoteText;
        private Label _mapLoad;
        private Label _characterName;
        private VisualElement _highSwatch;
        private Label _highPrefix;
        private Label _highJob;
        private Label _characterCount;
        private Button _switchButton;
        private CharacterSwitcher _switcher;
        private VisualElement _previewImage;
        private Button _ready;
        private VisualElement _readyCheck;
        private IVisualElementScheduledItem _readyPulse;
        private Label _readyTitle;
        private Label _readySubtitle;
        private VisualElement _readyNote;
        private Label _readyNoteText;
        private Button _observe;
        private Label _observeTitle;
        private Label _observeSubtitle;
        private VisualElement _music;
        private Button _musicToggle;
        private Label _musicTitle;
        private Slider _musicVolume;
        private bool _musicDragging;
        private Button _quit;
        private Label _quitLabel;
        private Label _serverName;
        private Label _headerPlayers;
        private VisualElement _headerRoundDot;
        private Label _headerRound;
        private Button _backToRound;
        private VisualElement _admin;
        private Button _adminSwitch;

        private string _activeTab = TabServerInfo;
        /// <summary>The tab whose content is mounted; its content eases in only when this changes, not on a repaint.</summary>
        private string _shownTab;
        /// <summary>The round as last painted (state and tone); null before the first snapshot. A change flashes the card.</summary>
        private (RoundState State, LobbyTone Tone)? _roundShown;
        /// <summary>Ready's look as last painted; null before the first snapshot. Readying up pops the check in.</summary>
        private bool? _readyConfirmed;
        /// <summary>The character as last painted (name, High job, department); a change eases the plate and model in.</summary>
        private string _characterShown;
        private bool _isAdmin;
        private bool _adminActive;
        private bool _quitArmed;
        private IVisualElementScheduledItem _quitDisarm;
        private LobbySessionInfo _session;
        private int _lastCountdownSeconds;
        private StationLoadState _stationLoadState;
        private string _stationName = "";
        private Texture _previewTexture;
        private int _readyCount;
        private int _onlineCount;

        public event Action CharacterCreatorRequested;
        /// <summary>The player dragged the character on the stage: degrees to turn it by (positive turns it right).</summary>
        public event Action<float> CharacterTurned;
        /// <summary>Ready before the round (a toggle). During a round the button opens the Join picker instead.</summary>
        public event Action ReadyRequested;
        /// <summary>The Join picker's Join, with the chosen job (lobby effort Phase 6).</summary>
        public event Action<string> JoinRequested;
        /// <summary>Observe: a ghost at once, before or during the round (Decision 9).</summary>
        public event Action ObserveRequested;
        public event Action QuitRequested;
        /// <summary>"Report a bug": the host opens the bug report dialog (<c>sandbox-server.md</c> §7).</summary>
        public event Action BugReportRequested;
        /// <summary>"Back to round" in the in-round Escape menu.</summary>
        public event Action BackToRoundRequested;
        public event Action MusicToggleRequested;
        public event Action MusicNextRequested;
        public event Action<float> MusicVolumeChanged;
        public event Action<OocChannel, string> ChatSubmitted;
        public event Action<ServerSetting, ServerSettings> ServerSettingsChanged;
        public event Action<RoundAdminAction> RoundAdminRequested;
        public event Action<int, MapStopChoice, string> MapStopResolved;
        /// <summary>The shell was hidden; the Settings screen stops listening for a key.</summary>
        public event Action Hidden;

        public LobbyView(LobbyAssetCatalog catalog)
        {
            _catalog = catalog;
        }

        /// <summary>The player's UI scale (the shell PanelSettings' scale), so the scaled root still honours it.</summary>
        public Func<float> UserScale { get; set; }

        /// <summary>The shell's own root, which covers the screen: the Settings prompt sits on it.</summary>
        public VisualElement Root => _root;

        /// <summary>
        /// The element the shared Settings screen fills (LobbyUiSubSystem mounts it). The Settings tab re-parents it,
        /// so the screen keeps its sub-tab and state across tab switches.
        /// </summary>
        public VisualElement SettingsHost => _settingsHost ??= CreateSettingsHost();

        public bool IsVisible => _root != null && _root.resolvedStyle.display != DisplayStyle.None;

        public string ActiveTab => _activeTab;

        public bool HasLastRound => _lastRound?.Model != null;

        /// <summary>The switcher popover beside "Switch character" (lobby effort Phase 5); the host owns its events.</summary>
        public CharacterSwitcher Switcher => _switcher;

        /// <summary>The Join picker (lobby effort Phase 6); the host feeds it with <see cref="SetJoinData"/>.</summary>
        public LobbyJoinPicker JoinPicker => _join;

        /// <summary>The question about the station AI, which the player answers before they play; the host owns its events.</summary>
        public LobbyAiNotice AiNotice => _aiNotice;

        public LobbyVoiceDownload VoiceDownload => _voiceDownload;

        /// <summary>Hosts the character switcher; "Switch character" and the Join picker's "Change" toggle it.</summary>
        public void MountSwitcher(CharacterSwitcher switcher)
        {
            if (_root == null || switcher == null) return;
            _switcher = switcher;
            switcher.Mount(_root, _switchButton, _join.ChangeButton);
            switcher.Closed += SyncSwitchButton;
        }

        /// <summary>Switch character is the white plate with its notch while the switcher is open above it.</summary>
        private void SyncSwitchButton()
        {
            if (_switchButton == null) return;
            bool open = _switcher != null && _switcher.IsOpen && (_join == null || !_join.IsOpen);
            _switchButton.EnableInClassList("lobby__switch--open", open);
            _switchChevron?.EnableInClassList("lobby__icon--chevron-down", !open);
            _switchChevron?.EnableInClassList("lobby__icon--chevron-up", open);
        }

        private static VisualElement CreateSettingsHost()
        {
            VisualElement host = new() { name = "lobby-settings-host" };
            host.AddToClassList("lobby__settings-host");
            return host;
        }

        public void Attach(VisualElement layerRoot)
        {
            VisualTreeAsset template = _catalog != null ? _catalog.LobbyTemplate : null;
            if (template == null)
            {
                Debug.LogError("[Lobby] LobbyAssetCatalog has no lobby template. Run SS3D → Data → Rebuild All UI Catalogs.");
                return;
            }

            TemplateContainer tree = template.CloneTree();
            _root = tree.Q("lobby-shell-surface");
            _root.RemoveFromHierarchy();
            _root.pickingMode = PickingMode.Position;
            BindSidebar();
            BindMain();

            _serverInfo = new LobbyServerInfoView();
            _chat = new LobbyChatView(_textEntry);
            _chat.Submitted += (channel, text) => ChatSubmitted?.Invoke(channel, text);
            _players = new LobbyPlayersView();
            _serverSettings = new LobbyServerSettingsView(_textEntry);
            _serverSettings.Changed += (field, settings) => ServerSettingsChanged?.Invoke(field, settings);
            _serverSettings.RoundAdminRequested += action => RoundAdminRequested?.Invoke(action);
            _lastRound = new LobbyLastRoundView();
            _mapStop = new LobbyMapStopPrompt(_textEntry);
            _mapStop.Resolved += (token, choice, name) => MapStopResolved?.Invoke(token, choice, name);
            _root.Add(_mapStop.Root);
            _aiNotice = new LobbyAiNotice();
            _root.Add(_aiNotice.Root);
            _join = new LobbyJoinPicker(_root.Q("lobby-join"), _catalog);
            _join.JoinRequested += job => JoinRequested?.Invoke(job);
            _join.ChangeRequested += anchor => _switcher?.Toggle(anchor, false);

            _root.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);

            layerRoot.Add(_root);
            // LobbySettings: the whole shell's scale over the player's UI Scale, and each part's own.
            _scaler = new LobbyScaler(layerRoot, _root, UserScale);
            _unfit = UiReferenceScale.Fit(layerRoot, _root, () => _scaler.ShellScale);
            RefreshTabs();
            ShowTab(_activeTab);
            ApplyPreviewTexture();
            // The stage's one ambient loop: the floor glow breathes in the department's colour (Lobby.uss eases it).
            _floorBreath = UiMotion.Pulse(_stageFloor, FloorBreathMilliseconds);
            SetVisible(true);
        }

        public void Detach()
        {
            CharacterCreatorRequested = null;
            CharacterTurned = null;
            ReadyRequested = null;
            JoinRequested = null;
            ObserveRequested = null;
            QuitRequested = null;
            BugReportRequested = null;
            BackToRoundRequested = null;
            MusicToggleRequested = null;
            MusicNextRequested = null;
            MusicVolumeChanged = null;
            ChatSubmitted = null;
            ServerSettingsChanged = null;
            RoundAdminRequested = null;
            MapStopResolved = null;
            Hidden = null;
            _mapStop?.Reset();
            _aiNotice?.Reset();
            _settingsHost?.RemoveFromHierarchy();
            _textEntry.Exit();
            UiMotion.StopPulse(_stageFloor, _floorBreath);
            _floorBreath = null;
            UiMotion.StopPulse(_ready, _readyPulse);
            _readyPulse = null;
            _shownTab = null;
            _roundShown = null;
            _readyConfirmed = null;
            _characterShown = null;
            _unfit?.Invoke();
            _unfit = null;
            _scaler?.Stop();
            _scaler = null;
            _root?.RemoveFromHierarchy();
            _root = null;
        }

        public void SetVisible(bool visible)
        {
            if (_root == null) return;
            bool wasVisible = _root.style.display != DisplayStyle.None;
            if (!visible)
            {
                _textEntry.Exit();
                _switcher?.Close();
                _join?.Close();
                Disarm();
                Hidden?.Invoke();
            }

            _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            _root.pickingMode = visible ? PickingMode.Position : PickingMode.Ignore;
            // The floor glow rests while nobody can see it (the round's Escape menu is the shell too).
            if (visible) _floorBreath?.Resume();
            else _floorBreath?.Pause();
            // Focus starts on Ready (or Observe when Ready can't be pressed), per the canvas annotations.
            if (visible && !wasVisible) _root.schedule.Execute(FocusEntry).ExecuteLater(1);
        }

        private void FocusEntry()
        {
            if (_root == null || _mapStop.IsOpen || _aiNotice.IsOpen || _join.IsOpen) return;
            if (_ready.enabledSelf) _ready.Focus();
            else if (_observe.enabledSelf) _observe.Focus();
        }

        // ---- Binding ----

        private void BindSidebar()
        {
            _roundSection = _root.Q("lobby-round");
            _roundDot = _root.Q("lobby-round-dot");
            _roundStatus = _root.Q<Label>("lobby-round-status");
            _roundCaption = _root.Q<Label>("lobby-round-caption");
            _timerWrap = _root.Q("lobby-round-timer-wrap");
            _timer = _root.Q<Label>("lobby-round-timer");
            _roundNote = _root.Q("lobby-round-note");
            _roundNoteText = _root.Q<Label>("lobby-round-note-text");
            _mapLoad = _root.Q<Label>("lobby-map-load-status");
            _voiceDownload = new LobbyVoiceDownload(_root.Q<Label>("lobby-voice-download"));

            _stage = _root.Q("lobby-character-stage");
            _stagePlate = _root.Q("lobby-stage-plate");
            _stageFloor = _root.Q("lobby-stage-floor");
            Button figure = _root.Q<Button>("lobby-character");
            // A click opens the character window; a drag turns the character instead.
            figure.clicked += () =>
            {
                if (_figureWasDragged) return;
                CharacterCreatorRequested?.Invoke();
            };
            figure.RegisterCallback<PointerDownEvent>(OnFigurePointerDown, TrickleDown.TrickleDown);
            figure.RegisterCallback<PointerMoveEvent>(OnFigurePointerMove, TrickleDown.TrickleDown);
            figure.RegisterCallback<PointerUpEvent>(_ => _figurePressed = false, TrickleDown.TrickleDown);
            figure.RegisterCallback<PointerCaptureOutEvent>(_ => _figurePressed = false);
            _root.Q<Button>("lobby-edit-character").clicked += () => CharacterCreatorRequested?.Invoke();
            _switchButton = _root.Q<Button>("lobby-switch-character");
            _switchChevron = _root.Q("lobby-switch-chevron");
            // The button sits under the character, near the screen's bottom: the switcher opens above it.
            _switchButton.clicked += () =>
            {
                _switcher?.ToggleAbove(_switchButton);
                SyncSwitchButton();
            };
            _characterName = _root.Q<Label>("lobby-character-name");
            _highSwatch = _root.Q("lobby-high-swatch");
            _highPrefix = _root.Q<Label>("lobby-high-prefix");
            _highJob = _root.Q<Label>("lobby-high-job");
            _characterCount = _root.Q<Label>("lobby-character-count");
            _previewImage = _root.Q("lobby-preview-image");

            _ready = _root.Q<Button>("lobby-ready");
            _ready.clicked += OnReadyClicked;
            _readyCheck = _root.Q("lobby-ready-check");
            _readyTitle = _root.Q<Label>("lobby-ready-title");
            _readySubtitle = _root.Q<Label>("lobby-ready-subtitle");
            _readyNote = _root.Q("lobby-ready-note");
            _readyNoteText = _root.Q<Label>("lobby-ready-note-text");
            _observe = _root.Q<Button>("lobby-observe");
            _observe.clicked += () => ObserveRequested?.Invoke();
            _observeTitle = _root.Q<Label>("lobby-observe-title");
            _observeSubtitle = _root.Q<Label>("lobby-observe-subtitle");

            _music = _root.Q("lobby-music");
            _musicToggle = _root.Q<Button>("lobby-music-toggle");
            _musicToggle.clicked += () => MusicToggleRequested?.Invoke();
            _musicTitle = _root.Q<Label>("lobby-music-title");
            _root.Q<Button>("lobby-music-next").clicked += () => MusicNextRequested?.Invoke();
            _musicVolume = _root.Q<Slider>("lobby-music-volume");
            _musicVolume.RegisterValueChangedCallback(e => MusicVolumeChanged?.Invoke(e.newValue));
            _musicVolume.RegisterCallback<PointerDownEvent>(_ => _musicDragging = true, TrickleDown.TrickleDown);
            _musicVolume.RegisterCallback<PointerUpEvent>(_ => _musicDragging = false, TrickleDown.TrickleDown);
            _musicVolume.RegisterCallback<PointerCaptureOutEvent>(_ => _musicDragging = false);

            _root.Q<Button>("lobby-report-bug").clicked += () => BugReportRequested?.Invoke();
            _quit = _root.Q<Button>("lobby-quit");
            _quitLabel = _root.Q<Label>("lobby-quit-label");
            _quit.clicked += OnQuitClicked;
            _quit.RegisterCallback<FocusOutEvent>(_ => Disarm());
            _quit.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Escape || !_quitArmed) return;
                Disarm();
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
        }

        private void BindMain()
        {
            _main = _root.Q("lobby-shell-window");
            _serverName = _root.Q<Label>("lobby-server-name");
            _headerPlayers = _root.Q<Label>("lobby-header-players");
            // The player count is a link: it opens the Players tab, in the round's Escape menu too.
            _headerPlayers.RegisterCallback<ClickEvent>(_ => SelectTab(TabPlayers));
            _headerRoundDot = _root.Q("lobby-header-round-dot");
            _headerRound = _root.Q<Label>("lobby-header-round");
            _backToRound = _root.Q<Button>("lobby-back-to-round");
            _backToRound.clicked += () => BackToRoundRequested?.Invoke();
            _tabContent = _root.Q("lobby-tab-content");
            foreach (string key in TabOrder)
            {
                Button tab = _root.Q<Button>("tab-" + key);
                string captured = key;
                tab.clicked += () => SelectTab(captured);
                _tabs[key] = tab;
            }

            _admin = _root.Q("lobby-admin");
            _adminSwitch = _root.Q<Button>("lobby-admin-switch");
            _adminSwitch.clicked += ToggleAdmin;
            SetServerInfo(null, "", null, null, "", null);
        }

        /// <summary>Screen px of travel before a press on the character counts as a drag, not a click.</summary>
        private const float FigureDragThreshold = 4f;

        /// <summary>Degrees the character turns per screen px dragged: a full turn across about 900 px.</summary>
        private const float FigureDegreesPerPixel = 0.4f;

        private void OnFigurePointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0) return;
            _figurePressed = true;
            _figureDragged = 0f;
            _figureWasDragged = false;
        }

        private void OnFigurePointerMove(PointerMoveEvent evt)
        {
            if (!_figurePressed) return;
            float dx = evt.deltaPosition.x;
            _figureDragged += Mathf.Abs(dx);
            if (_figureDragged >= FigureDragThreshold) _figureWasDragged = true;
            // Drag right turns the character to its left, as if spinning it by the shoulder.
            if (_figureWasDragged && dx != 0f) CharacterTurned?.Invoke(-dx * FigureDegreesPerPixel);
        }

        /// <summary>Ready toggles before the round; during it the button is Join and opens the picker (lobby.md §7).</summary>
        private void OnReadyClicked()
        {
            if (_session.State == RoundState.Ongoing)
            {
                _switcher?.Close();
                _join.Open();
            }
            else ReadyRequested?.Invoke();
        }

        // ---- Quit: two clicks within 3 s ----

        private void OnQuitClicked()
        {
            if (_quitArmed)
            {
                Disarm();
                QuitRequested?.Invoke();
                return;
            }

            _quitArmed = true;
            _quitLabel.text = "CLICK AGAIN TO QUIT";
            _quit.AddToClassList("lobby__quit--armed");
            _quitDisarm?.Pause();
            _quitDisarm = _quit.schedule.Execute(Disarm);
            _quitDisarm.ExecuteLater(QuitArmMilliseconds);
        }

        private void Disarm()
        {
            if (!_quitArmed || _quit == null) return;
            _quitArmed = false;
            _quitDisarm?.Pause();
            _quitLabel.text = "QUIT TO MENU";
            _quit.RemoveFromClassList("lobby__quit--armed");
        }

        // ---- Keys ----

        private void OnKeyDown(KeyDownEvent e)
        {
            if (e.keyCode != KeyCode.Tab || !e.ctrlKey || _mapStop.IsOpen || _aiNotice.IsOpen || _join.IsOpen) return;
            int index = Array.IndexOf(TabOrder, _activeTab);
            for (int step = 1; step <= TabOrder.Length; step++)
            {
                string next = TabOrder[(index + (e.shiftKey ? -step : step) % TabOrder.Length + TabOrder.Length) % TabOrder.Length];
                if (!TabShown(next)) continue;
                SelectTab(next);
                _tabs[next].Focus();
                break;
            }

            e.StopPropagation();
        }

        // ---- Tabs ----

        private bool TabShown(string key) => key switch
        {
            TabLastRound => HasLastRound,
            TabServerSettings => _isAdmin && _adminActive,
            _ => true,
        };

        public void SelectTab(string key)
        {
            if (!TabShown(key)) key = TabServerInfo;
            _activeTab = key;
            RefreshTabs();
            ShowTab(key);
        }

        private void RefreshTabs()
        {
            if (_root == null) return;
            foreach ((string key, Button tab) in _tabs)
            {
                tab.EnableInClassList("lobby__tab--hidden", !TabShown(key));
                tab.EnableInClassList("lobby__tab--active", key == _activeTab);
            }

            _admin.EnableInClassList("lobby__admin--hidden", !_isAdmin);
            _adminSwitch.EnableInClassList("lobby__switch-toggle--on", _adminActive);
            bool wide = Array.IndexOf(WideTabs, _activeTab) >= 0;
            _main?.EnableInClassList("lobby__main--wide", wide);
            _stage?.EnableInClassList("lobby__stage--covered", wide);
        }

        private void ShowTab(string key)
        {
            if (_tabContent == null) return;
            // A focused field removed from the panel gets no FocusOut.
            _textEntry.Exit();
            _tabContent.Clear();
            VisualElement content = key switch
            {
                TabChat => _chat.Root,
                TabPlayers => _players.Root,
                TabSettings => SettingsHost,
                TabLastRound => _lastRound.Root,
                TabServerSettings => _serverSettings.Root,
                _ => _serverInfo.Root,
            };
            _tabContent.Add(content);
            // Opening Chat goes to its newest line; a same-tab repaint leaves the reader where they are.
            if (key == TabChat && _shownTab != key) _chat.Opened();
            // A real switch eases the content in from the side of the tab it came from (a later tab from the right);
            // re-showing the same tab (an admin or Last Round repaint) doesn't replay it.
            if (_shownTab != null && _shownTab != key)
            {
                bool forward = Array.IndexOf(TabOrder, key) > Array.IndexOf(TabOrder, _shownTab);
                content.EnableInClassList("ui-enter--right", forward);
                content.EnableInClassList("ui-enter--left", !forward);
                UiMotion.Enter(content);
            }

            _shownTab = key;
        }

        private void ToggleAdmin()
        {
            _adminActive = !_adminActive;
            // On adds Server Settings and opens it; off falls back to Server Info if it was open.
            if (_adminActive) _activeTab = TabServerSettings;
            else if (_activeTab == TabServerSettings) _activeTab = TabServerInfo;
            RefreshTabs();
            ShowTab(_activeTab);
        }

        // ---- Snapshots from the host ----

        public void SetSession(in LobbySessionInfo info, bool admin)
        {
            if (_root == null) return;
            _session = info;
            if (info.AutoStartSecondsLeft > 0) _lastCountdownSeconds = info.AutoStartSecondsLeft;
            if (admin != _isAdmin)
            {
                _isAdmin = admin;
                if (!admin) _adminActive = false;
                if (!TabShown(_activeTab)) _activeTab = TabServerInfo;
                RefreshTabs();
                ShowTab(_activeTab);
            }

            LobbyRoundStatus round = LobbySidebarModel.Round(info, _lastCountdownSeconds);
            // The round's state colours the section (its soft fill and left edge), its dot and its word (the UI bible's
            // colour coding); a change of state flashes the card once.
            Tone(_roundSection, "lb-tone", round.Tone);
            _roundSection.EnableInClassList("lb-tone--neutral", round.Tone == LobbyTone.Neutral);
            (RoundState State, LobbyTone Tone) roundShown = (info.State, round.Tone);
            if (_roundShown.HasValue && !_roundShown.Value.Equals(roundShown)) UiMotion.Flash(_roundSection, RoundFlashMilliseconds);
            _roundShown = roundShown;
            Tone(_roundDot, "lobby__dot", round.Tone);
            _roundStatus.text = round.Status;
            Tone(_roundStatus, "lobby__status", round.Tone);
            _roundCaption.text = round.Caption;
            _roundSection.EnableInClassList("lobby__round--waiting", round.Timer.Length == 0);
            _timer.text = round.Timer;
            _timerWrap.style.display = round.Timer.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _timerWrap.EnableInClassList("lobby__timer-wrap--held", round.Held);
            _roundNoteText.text = round.Note;
            _roundNote.style.display = round.Note.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _roundNote.EnableInClassList("lobby__note--warning", round.NoteTone == LobbyTone.Warning);
            _roundNote.Q("lobby-round-note-icon").style.display = round.Held ? DisplayStyle.Flex : DisplayStyle.None;

            _headerRound.text = round.Status;
            Tone(_headerRoundDot, "lobby__dot", round.Tone);

            LobbyEntryButton entry = LobbySidebarModel.Entry(info);
            _readyTitle.text = entry.Title.ToUpperInvariant();
            _readySubtitle.text = entry.Subtitle;
            _ready.SetEnabled(entry.Enabled);
            _ready.EnableInClassList("lobby__ready--disabled", !entry.Enabled);
            bool confirmed = entry.Look == LobbyButtonLook.Confirmed;
            _ready.EnableInClassList("lobby__ready--confirmed", confirmed);
            // Readying up pops the check in; the plate itself eases to the ok colour (Lobby.uss).
            if (confirmed && _readyConfirmed == false) UiMotion.Enter(_readyCheck);
            _readyConfirmed = confirmed;
            // A countdown runs (the lobby's, or the round warming up) and you can still ready up: Ready breathes.
            bool countdown = round.Tone == LobbyTone.Info || info.State == RoundState.WarmingUp;
            SetReadyPulse(countdown && entry.Enabled && entry.Look == LobbyButtonLook.Accent, round.Tone);
            _readyNoteText.text = entry.Note;
            _readyNote.EnableInClassList("lobby__entry-note--shown", entry.Note.Length > 0);

            LobbyEntryButton observe = LobbySidebarModel.Observe(info);
            _observeTitle.text = observe.Title.ToUpperInvariant();
            _observeSubtitle.text = observe.Subtitle;
            _observe.SetEnabled(observe.Enabled);
            _observe.EnableInClassList("lobby__observe--disabled", !observe.Enabled);

            _backToRound.EnableInClassList("lobby__back--shown", info.Spawned);
            // The picker belongs to a round the player can still join; it closes when that stops being true.
            if (!entry.Enabled || info.State != RoundState.Ongoing) _join.Close();
            _join.SetRoundTime(LobbySidebarModel.LongClock(info.TimerSeconds));
            _serverSettings.SetSession(info, _readyCount, _onlineCount);
            _serverInfo.RefreshUptime();
        }

        private static void Tone(VisualElement element, string block, LobbyTone tone)
        {
            element.EnableInClassList(block + "--live", tone == LobbyTone.Live);
            element.EnableInClassList(block + "--warning", tone == LobbyTone.Warning);
            element.EnableInClassList(block + "--info", tone == LobbyTone.Info);
        }

        /// <summary>
        /// Starts or stops Ready's breathing (Lobby.uss: lobby__ready--pulsing). It breathes in the round's colour, so
        /// the button carries the round's lb-tone class too.
        /// </summary>
        private void SetReadyPulse(bool on, LobbyTone tone)
        {
            Tone(_ready, "lb-tone", tone);
            _ready.EnableInClassList("lobby__ready--pulsing", on);
            if (on == (_readyPulse != null)) return;
            if (on)
            {
                _readyPulse = UiMotion.Pulse(_ready, ReadyPulseMilliseconds);
                return;
            }

            UiMotion.StopPulse(_ready, _readyPulse);
            _readyPulse = null;
        }

        /// <summary>Online and ready players, and the server's player cap.</summary>
        public void SetPlayers(int online, int ready, int cap)
        {
            _onlineCount = online;
            _readyCount = ready;
            if (_headerPlayers != null) _headerPlayers.text = cap > 0 ? $"{online}/{cap}" : online.ToString();
        }

        public void SetServerInfo(string name, string motd, string mode, string storyteller, string build, DateTimeOffset? started)
        {
            if (_root == null) return;
            _serverName.text = (string.IsNullOrEmpty(name) ? "Connecting…" : name).ToUpperInvariant();
            // Layout B's header keeps players and the round; map and mode live in Server Info's table.
            _serverInfo?.SetServer(motd, mode, storyteller, build, started);
        }

        /// <summary>The service whose language model plays the station AI, for Server Info; empty when none does.</summary>
        public void SetChatService(string service) => _serverInfo?.SetStationAi(service);

        public void SetRoundId(int roundId) => _serverInfo?.SetRound(roundId);

        public void SetStationLoadState(StationLoadState state, string stationName)
        {
            if (_root == null) return;
            _stationLoadState = state;
            _stationName = StationMaps.Title(stationName);
            _serverInfo.SetMap(_stationName);
            _serverSettings.SetStationLoadState(state, _stationName);
            // The sidebar mentions the map only while it is loading or can't be played.
            _mapLoad.text = state switch
            {
                StationLoadState.Loading => $"Loading map: {_stationName}…",
                StationLoadState.Initializing => $"Initializing station: {_stationName}…",
                StationLoadState.Failed => "The map failed to load",
                StationLoadState.Unplayable => $"{_stationName} can't start a round yet",
                _ => "",
            };
            _mapLoad.style.display = _mapLoad.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _mapLoad.EnableInClassList("lobby__map-load--loading", state is StationLoadState.Loading or StationLoadState.Initializing);
            _mapLoad.EnableInClassList("lobby__map-load--failed", state is StationLoadState.Failed or StationLoadState.Unplayable);
        }

        /// <summary>
        /// The selected character: its name, its High job and that job's department (none when nothing is High), and
        /// how many characters the player keeps.
        /// </summary>
        public void SetCharacter(string name, string highJob, Department department, int count, int cap)
        {
            if (_root == null) return;
            _characterName.text = string.IsNullOrWhiteSpace(name) ? "Unnamed" : name.Trim();
            bool hasHigh = !string.IsNullOrEmpty(highJob);
            _highSwatch.style.display = hasHigh ? DisplayStyle.Flex : DisplayStyle.None;
            _highPrefix.text = hasHigh ? "High:" : "No job preferences";
            _highJob.text = hasHigh ? highJob : "";
            // The stage takes the High job's department: its glyph, its name, the bar under the plate and the floor glow.
            foreach (Department each in Enum.GetValues(typeof(Department)))
            {
                string cls = DepartmentClass(each);
                bool on = hasHigh && each == department && cls != null;
                if (cls == null) continue;
                _highSwatch.EnableInClassList(cls, on);
                _highSwatch.EnableInClassList("lobby__icon--dept-" + each.ToString().ToLowerInvariant(), on);
                _highJob.EnableInClassList(cls, on);
                _stage?.EnableInClassList(cls, on);
            }

            _stage?.EnableInClassList("lobby__stage--neutral", !hasHigh || department == Department.None);

            // Another character (or its High job) takes the stage: the plate pops and the model rises, masking the
            // booth's swap. The 200 ms repaint sends the same character, which doesn't replay it.
            string shown = $"{_characterName.text}|{highJob}|{department}";
            if (_characterShown != null && _characterShown != shown)
            {
                _stagePlate?.AddToClassList("ui-enter--scale");
                UiMotion.Enter(_stagePlate);
                UiMotion.Enter(_previewImage, 60);
            }

            _characterShown = shown;

            _characterCount.text = $"{count}/{cap}";
            _root.Q<Button>("lobby-character").tooltip = $"Drag to turn {_characterName.text}; click to edit";
        }

        /// <summary>The class that sets a department's colour (<c>--dept</c>, Lobby.uss over ui-tokens.uss); null for none.</summary>
        public static string DepartmentClass(Department department) =>
            department == Department.None ? null : "lb-dept--" + department.ToString().ToLowerInvariant();

        /// <summary>
        /// The department's name as the lobby shows it. Cargo reads "Supply", the name its radio channel and ordering
        /// console use; the enum name still keys classes, icons and element names.
        /// </summary>
        public static string DepartmentName(Department department) => department switch
        {
            Department.None => "Other",
            Department.Cargo => "Supply",
            _ => department.ToString(),
        };

        public void SetPreviewTexture(Texture texture)
        {
            _previewTexture = texture;
            ApplyPreviewTexture();
        }

        private void ApplyPreviewTexture()
        {
            if (_previewImage == null) return;
            _join?.SetPortrait(_previewTexture);
            _previewImage.style.backgroundImage = _previewTexture switch
            {
                RenderTexture rt => Background.FromRenderTexture(rt),
                Texture2D tex => new StyleBackground(tex),
                _ => StyleKeyword.None,
            };
        }

        /// <summary>
        /// The music row (Decision 15). It's hidden in the in-round Escape menu: the music has faded and the game
        /// audio has taken over.
        /// </summary>
        public void SetMusic(bool visible, bool on, string title, float volume)
        {
            if (_root == null) return;
            _music.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            _music.EnableInClassList("lobby__music--off", !on);
            // On, the toggle's cell takes the active line (Lobby.uss: lobby__music-toggle--on).
            _musicToggle.EnableInClassList("lobby__music-toggle--on", on);
            _musicToggle.tooltip = on ? "Turn music off" : "Turn music on";
            string shown = string.IsNullOrEmpty(title) ? "—" : title;
            _musicTitle.text = on ? shown : "Off";
            if (!_musicDragging && Mathf.Abs(_musicVolume.value - volume) > 0.001f) _musicVolume.SetValueWithoutNotify(volume);
        }

        /// <summary>The Join picker's jobs, crew manifest and selected character (lobby effort Phase 6).</summary>
        public void SetJoinData(IReadOnlyList<SS3D.Systems.Roles.JobSlotInfo> jobs, string fallbackJob, Func<string, string> describe,
            IReadOnlyList<SS3D.Systems.Roles.CrewManifestEntry> manifest, CharacterPreferences preferences, string characterName) =>
            _join?.SetData(jobs, fallbackJob, describe, manifest, preferences, characterName);

        public void SetChat(IEnumerable<OocChatMessage> log, int version, bool admin, bool connected) =>
            _chat?.SetChat(log, version, admin, connected);

        /// <summary>True while the Players tab is on screen: the host builds its rows only then.</summary>
        public bool WantsPlayerList => _root != null && _activeTab == TabPlayers && IsVisible;

        /// <summary>The Players tab's rows (null while not connected); it keeps the last ones while another tab is open.</summary>
        public void SetPlayerList(LobbyPlayersSnapshot snapshot) => _players?.Set(snapshot);

        public void SetServerSettings(ServerSettings settings, MapListing[] maps, string status) =>
            _serverSettings?.SetServerSettings(settings, maps, status);

        /// <summary>Shows the admin's Stop confirmation while the map editor has unsaved edits (token 0 hides it).</summary>
        public void SetMapStopPrompt(int token, string editingMap, string error) => _mapStop?.Set(token, editingMap, error);

        /// <summary>
        /// Supplies the last outcome as this viewer sees it; null hides the tab. <paramref name="select"/> switches to
        /// it (once per round, chosen by the host), except from Server Settings or Chat.
        /// </summary>
        public void SetLastRound(RoundSummaryModel model, StyleSheet style, Func<string, Department> departmentOf, bool select)
        {
            if (_lastRound == null) return;
            bool changed = !ReferenceEquals(_lastRound.Model?.Outcome, model?.Outcome);
            // Never pull an admin out of the settings form or a player out of a chat line; the tab still appears.
            select &= _activeTab is not (TabServerSettings or TabChat);
            _lastRound.Set(model, style, departmentOf);
            if (!changed && !select) return;
            if (select && model != null)
            {
                SelectTab(TabLastRound);
                return;
            }

            if (!TabShown(_activeTab)) _activeTab = TabServerInfo;
            RefreshTabs();
            ShowTab(_activeTab);
        }
    }
}
