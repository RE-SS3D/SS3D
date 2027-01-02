using System;
using System.Collections.Generic;
using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet;
using FishNet.Transporting;
using SS3D.Attributes;
using SS3D.Core.Behaviours;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Inputs;
using SS3D.Systems.Screens;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace SS3D.Systems.Settings
{
    /// <summary>
    /// Client-local owner of <see cref="PlayerSettings"/> (2026-10_player-settings). Loads at boot, applies before
    /// the intro and lobby, and saves shortly after the last change. Views raise "set X" intents here and rebuild
    /// from <see cref="Settings"/> on <see cref="Changed"/>. Inert on a headless or dedicated server.
    /// </summary>
    [ProcessScoped("the player's saved settings")]
    public sealed class PlayerSettingsSubSystem : SubSystem
    {
        /// <summary>A slider drag fires many changes; write the file once it settles.</summary>
        private const float SaveDebounceSeconds = 0.5f;

        private PlayerSettingsStore _store;
        private bool _active;
        private bool _focused = true;
        private float _saveDueTime = -1f;
        private InputAction _toggleHoverHints;
        private readonly PlayerDisplayApplier _display = new();
        private readonly DisplayChangeConfirmation<WindowState> _windowConfirmation = new();

        /// <summary>Resolution and window mode as last confirmed; what a revert restores.</summary>
        private readonly struct WindowState
        {
            public readonly int Width;
            public readonly int Height;
            public readonly PlayerWindowMode Mode;

            public WindowState(PlayerDisplaySettings display)
            {
                Width = display.ResolutionWidth;
                Height = display.ResolutionHeight;
                Mode = display.WindowMode;
            }

            public void WriteTo(PlayerDisplaySettings display)
            {
                display.ResolutionWidth = Width;
                display.ResolutionHeight = Height;
                display.WindowMode = Mode;
            }
        }

        /// <summary>Current values. Read-only for callers: change them through the Set methods.</summary>
        public PlayerSettings Settings { get; private set; } = new();

        public event Action Changed;

        /// <summary>The Display values this machine starts with, before the player changes any.</summary>
        public static PlayerDisplaySettings DisplayDefaults => PlayerDisplayApplier.MachineDefaults();

        public static bool IsHeadless =>
#if UNITY_SERVER
            true;
#else
            UnityEngine.Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
#endif

        protected override void OnAwake()
        {
            base.OnAwake();
            if (IsHeadless) return;

            _active = true;
            _store = new PlayerSettingsStore(PlayerSettingsStore.DefaultPath, PlayerDisplayApplier.MachineDefaults, PlayerDisplayApplier.IsWeakCard);
            Settings = _store.Load();
            _focused = UnityEngine.Application.isFocused;
            UnityEngine.Application.focusChanged += HandleFocusChanged;
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
            _display.Enable(transform);
            _display.ApplyAtBoot(Settings.Display);
            ApplyWorld();
        }

        protected override void OnStart()
        {
            base.OnStart();
            // AudioMixer.SetFloat is ignored when called from Awake, so the first apply waits for Start.
            if (!_active) return;
            ApplyAudio();
            // InputSubSystem is created after this one in SystemsBootstrap; by Start it exists.
            ApplyControls();
            BindHoverHintsKey();
            if (InstanceFinder.ClientManager != null) InstanceFinder.ClientManager.OnClientConnectionState += HandleClientConnectionState;
            if (InstanceFinder.ServerManager != null) InstanceFinder.ServerManager.OnServerConnectionState += HandleServerConnectionState;
        }

        protected override void OnDestroyed()
        {
            UnityEngine.Application.focusChanged -= HandleFocusChanged;
            if (InstanceFinder.ClientManager != null) InstanceFinder.ClientManager.OnClientConnectionState -= HandleClientConnectionState;
            if (InstanceFinder.ServerManager != null) InstanceFinder.ServerManager.OnServerConnectionState -= HandleServerConnectionState;
            if (_toggleHoverHints != null) _toggleHoverHints.performed -= HandleToggleHoverHints;
            _toggleHoverHints = null;
            _capture?.Dispose();
            _capture = null;
            if (_active && _windowConfirmation.IsPending) RevertDisplayChange();
            if (_saveDueTime >= 0f) SaveNow();
            if (_active) _display.Disable();
            base.OnDestroyed();
        }

        public void SetVolume(PlayerVolume volume, float linear)
        {
            Settings.Audio.Set(volume, linear);
            CommitAudio();
        }

        public void SetMuteAll(bool muted)
        {
            Settings.Audio.MuteAll = muted;
            CommitAudio();
        }

        public void SetMuteWhenUnfocused(bool muted)
        {
            Settings.Audio.MuteWhenUnfocused = muted;
            CommitAudio();
        }

        /// <summary>Menu music (main menu and lobby) on or off; its level is the Music volume.</summary>
        public void SetMenuMusic(bool on)
        {
            Settings.Audio.MenuMusic = on;
            MenuMusicSubSystem.Enabled = on;
            ScheduleSave();
            Changed?.Invoke();
        }

        public void SetVoiceTyping(bool on) => ChangeVoice(v => v.Enabled = on);

        /// <summary>The voice typing microphone by name; empty is the system default.</summary>
        public void SetVoiceMicrophone(string device) => ChangeVoice(v => v.Microphone = device ?? string.Empty);

        public void SetVoiceSendOnRelease(bool on) => ChangeVoice(v => v.SendOnRelease = on);

        public void SetStationVoice(bool on) => ChangeVoice(v => v.StationVoice = on);

        public void SetStationVoiceStyle(StationVoiceStyle style) => ChangeVoice(v => v.StationVoiceStyle = style);

        /// <summary>Remembers whether the player's words may go to the station AI that <paramref name="service"/> runs; no reset forgets it.</summary>
        public void AnswerAiService(string service, bool allows)
        {
            Settings.AnswerAiService(service, allows);
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>Nothing to apply: VoiceTypingSubSystem reads these when the key goes down, and StationVoiceSubSystem at each line.</summary>
        private void ChangeVoice(Action<PlayerVoiceSettings> change)
        {
            change(Settings.Voice);
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>The Audio tab's Reset to defaults (Decision 13).</summary>
        public void ResetAudio()
        {
            Settings.Audio = new PlayerAudioSettings();
            Settings.Voice = new PlayerVoiceSettings();
            CommitAudio();
        }

        /// <summary>Seconds left on the "Keep these settings?" prompt, or 0 when nothing awaits confirmation.</summary>
        public float DisplayConfirmationSecondsLeft => _windowConfirmation.SecondsLeft(Time.unscaledTime);

        public bool DisplayConfirmationPending => _windowConfirmation.IsPending;

        /// <summary>What a pending resolution/window change reverts to; false when nothing awaits confirmation.</summary>
        public bool TryGetDisplayRevertTarget(out Vector2Int resolution, out PlayerWindowMode mode)
        {
            resolution = default;
            mode = default;
            if (!_windowConfirmation.IsPending) return false;
            PlayerDisplaySettings previous = new();
            _windowConfirmation.Previous.WriteTo(previous);
            resolution = PlayerDisplayApplier.CurrentResolution(previous);
            mode = previous.WindowMode;
            return true;
        }

        /// <summary>The display's own size, which a 0×0 saved resolution stands for.</summary>
        public Vector2Int NativeResolution => PlayerDisplayApplier.Native;

        /// <summary>Sizes the Resolution dropdown offers, largest first.</summary>
        public Vector2Int[] ResolutionChoices => PlayerDisplayApplier.ResolutionChoices();

        /// <summary>The resolution in effect: the saved one if the display offers it, else native.</summary>
        public Vector2Int CurrentResolution => PlayerDisplayApplier.CurrentResolution(Settings.Display);

        public bool StpSupported => PlayerDisplayApplier.StpSupported;

        public void SetResolution(Vector2Int size) => ChangeWindow(d =>
        {
            d.ResolutionWidth = size.x;
            d.ResolutionHeight = size.y;
        });

        public void SetWindowMode(PlayerWindowMode mode) => ChangeWindow(d => d.WindowMode = mode);

        /// <summary>Keeps a resolution/window change; without this it reverts after 15 s (Decision 3).</summary>
        public void ConfirmDisplayChange()
        {
            _windowConfirmation.Confirm();
            ScheduleSave();
            Changed?.Invoke();
        }

        public void RevertDisplayChange()
        {
            if (!_windowConfirmation.IsPending) return;
            _windowConfirmation.Previous.WriteTo(Settings.Display);
            _windowConfirmation.Confirm();
            _display.ApplyWindow(Settings.Display);
            ScheduleSave();
            Changed?.Invoke();
        }

        public void SetVSync(bool on) => ChangeQuality(d => d.VSync = on);

        public void SetFrameCap(int cap) => ChangeQuality(d => d.FrameCap = cap);

        public void SetQuality(PlayerQualityTier tier) => ChangeQuality(d => PlayerDisplayPlan.ChangeTier(d, tier, PlayerDisplayApplier.IsWeakCard));

        public void SetRenderScale(float scale) => ChangeQuality(d => d.RenderScale = scale);

        /// <summary>What the rows beside the quality preset start at, on this computer and the current tier.</summary>
        public TierDefaults TierDefaults => PlayerDisplayPlan.DefaultsFor(Settings.Display.Quality, PlayerDisplayApplier.IsWeakCard);

        public void SetUpscaler(PlayerUpscaler upscaler) => ChangeQuality(d => d.Upscaler = upscaler);

        public void SetAntiAliasing(PlayerAntiAliasing antiAliasing) => ChangeQuality(d => d.AntiAliasing = antiAliasing);

        /// <summary>Display-only overlay toggle; nothing to apply to the engine, the FPS view reads it on Changed.</summary>
        public void SetShowFps(bool on)
        {
            Settings.Display.ShowFps = on;
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>Display-only overlay toggle, like <see cref="SetShowFps"/>; the corner readout polls it.</summary>
        public void SetShowPing(bool on)
        {
            Settings.Display.ShowPing = on;
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>The OOC column keeps its recent lines up instead of fading them; OocColumnController reads it each frame.</summary>
        public void SetOocColumnAlwaysVisible(bool on)
        {
            Settings.Display.OocColumnAlwaysVisible = on;
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>The key hints under the chat box, on or off; LocalSpeechBubbleController reads it while composing.</summary>
        public void SetShowChatHints(bool on)
        {
            Settings.Display.ShowChatHints = on;
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>Filters <paramref name="channel"/> out of the OOC column, or back in; OocColumnController reads it each frame.</summary>
        public void SetOocColumnHidden(OocColumnFilter channel, bool hidden)
        {
            Settings.Display.OocColumnHidden = hidden
                ? Settings.Display.OocColumnHidden | channel
                : Settings.Display.OocColumnHidden & ~channel;
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>Where the OOC column's tab sits (its centre as a fraction of the screen); saved when a drag ends.</summary>
        public void SetOocColumnTabPosition(UnityEngine.Vector2 position)
        {
            Settings.Display.OocColumnTabPosition = new UnityEngine.Vector2(Mathf.Clamp01(position.x), Mathf.Clamp01(position.y));
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>How tall the OOC column's open panel is (a fraction of the screen, 0 for all the room); saved when a drag ends.</summary>
        public void SetOocColumnHeight(float fraction)
        {
            Settings.Display.OocColumnHeight = float.IsNaN(fraction) ? 0f : Mathf.Clamp01(fraction);
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>Display-only overlay toggle; LogIndicatorView applies it to the console.</summary>
        public void SetShowLogIndicator(bool on)
        {
            Settings.Display.ShowLogIndicator = on;
            ScheduleSave();
            Changed?.Invoke();
        }

        public void SetSendErrorReports(bool on)
        {
            Settings.Display.SendErrorReports = on;
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>Classic wall height for this player; <see cref="ClassicWallHeight"/> applies it to the world.</summary>
        public void SetClassicWalls(bool on)
        {
            Settings.Display.ClassicWalls = on;
            ApplyWorld();
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>Outline and name label under the cursor, on or off; <see cref="HoverHints"/> carries it to the views.</summary>
        public void SetShowHoverHints(bool on)
        {
            Settings.Display.ShowHoverHints = on;
            ApplyWorld();
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>Flashes that darken the view instead of whiting it out; the next flash reads it.</summary>
        public void SetDarkFlashes(bool on)
        {
            Settings.Display.DarkFlashes = on;
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>Alternative camera controls on or off; <see cref="AlternativeCameraControls"/> carries it to the camera.</summary>
        public void SetAlternativeCamera(bool on)
        {
            Settings.Display.AlternativeCamera = on;
            ApplyWorld();
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>The Toggle Hints key flips the setting, so the Display tab and the next launch agree with it.</summary>
        private void BindHoverHintsKey()
        {
            if (_toggleHoverHints != null || !SubSystems.TryGet(out InputSubSystem input)) return;
            _toggleHoverHints = input.ToggleHoverHints;
            _toggleHoverHints.performed += HandleToggleHoverHints;
        }

        private void HandleToggleHoverHints(InputAction.CallbackContext context) =>
            SetShowHoverHints(!Settings.Display.ShowHoverHints);

        /// <summary>Called on slider release, not per drag step (Decision 8).</summary>
        public void SetUiScale(float scale)
        {
            Settings.Display.UiScale = PlayerDisplaySettings.SnapUiScale(scale);
            _display.ApplyUiScale(Settings.Display.UiScale);
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>The Display tab's Reset to defaults. A changed resolution or window mode still asks to be kept.</summary>
        public void ResetDisplay()
        {
            WindowState before = new(Settings.Display);
            Settings.Display = PlayerDisplayApplier.MachineDefaults();
            if (!before.Equals(new WindowState(Settings.Display))) _windowConfirmation.Begin(before, Time.unscaledTime);
            _display.ApplyAll(Settings.Display);
            ApplyWorld();
            ScheduleSave();
            Changed?.Invoke();
        }

        /// <summary>
        /// Screen-space UI panels register here so UI Scale reaches them (Decision 8). Shared assets are scaled once.
        /// </summary>
        public void RegisterUiPanel(PanelSettings panel)
        {
            if (_active) _display.RegisterPanel(panel);
        }

        private void ChangeWindow(Action<PlayerDisplaySettings> change)
        {
            WindowState before = new(Settings.Display);
            change(Settings.Display);
            Settings.Display.Sanitize();
            if (before.Equals(new WindowState(Settings.Display))) return;
            _windowConfirmation.Begin(before, Time.unscaledTime);
            _display.ApplyWindow(Settings.Display);
            ScheduleSave();
            Changed?.Invoke();
        }

        private void ChangeQuality(Action<PlayerDisplaySettings> change)
        {
            change(Settings.Display);
            Settings.Display.Sanitize();
            _display.ApplyQuality(Settings.Display);
            ScheduleSave();
            Changed?.Invoke();
        }

        private IDisposable _capture;

        /// <summary>Row id waiting for its next key, or null.</summary>
        public string CapturingRowId { get; private set; }

        /// <summary>The last rebind outcome worth telling the player ("Use is now Q"), or null.</summary>
        public string ControlsNotice { get; private set; }

        /// <summary>True when <see cref="ControlsNotice"/> explains a refused key rather than a swap.</summary>
        public bool ControlsNoticeRefused { get; private set; }

        /// <summary>Bumps with every new <see cref="ControlsNotice"/>, so a view shows each one once.</summary>
        public int ControlsNoticeVersion { get; private set; }

        /// <summary>The Controls tab's rows; empty before InputSubSystem exists.</summary>
        public IReadOnlyList<KeybindRow> KeybindRows =>
            SubSystems.TryGet(out InputSubSystem input) ? input.BuildKeybindRows() : Array.Empty<KeybindRow>();

        /// <summary>Starts listening for the row's new key; Escape (or <see cref="CancelKeyCapture"/>) cancels.</summary>
        public void BeginKeyCapture(string rowId)
        {
            if (!_active || !SubSystems.TryGet(out InputSubSystem input)) return;
            _capture?.Dispose();
            CapturingRowId = rowId;
            ControlsNotice = null;
            _capture = input.CaptureNextButton(path =>
            {
                _capture = null;
                CapturingRowId = null;
                KeybindResult result = input.Rebind(rowId, path);
                ControlsNotice = result.Notice;
                ControlsNoticeRefused = !result.Accepted;
                if (result.Notice != null) ControlsNoticeVersion++;
                if (result.Accepted) StoreBindings(input);
                Changed?.Invoke();
            }, () =>
            {
                _capture = null;
                CapturingRowId = null;
                Changed?.Invoke();
            });
            Changed?.Invoke();
        }

        public void CancelKeyCapture()
        {
            if (_capture == null) return;
            _capture.Dispose();
            _capture = null;
            CapturingRowId = null;
            Changed?.Invoke();
        }

        /// <summary>The Controls tab's Reset to defaults: every binding.</summary>
        public void ResetControls()
        {
            CancelKeyCapture();
            Settings.Controls = new PlayerControlsSettings();
            ControlsNotice = null;
            ApplyControls();
            ScheduleSave();
            Changed?.Invoke();
        }

        private void ApplyControls()
        {
            if (!_active || !SubSystems.TryGet(out InputSubSystem input)) return;
            input.LoadBindingOverrides(Settings.Controls.BindingOverrides, Settings.Controls.SystemBindingOverrides);
        }

        private void StoreBindings(InputSubSystem input)
        {
            Settings.Controls.BindingOverrides = input.SaveBindingOverrides();
            Settings.Controls.SystemBindingOverrides = input.SaveSystemBindingOverrides();
            ScheduleSave();
        }

        /// <summary>Writes pending changes now instead of after the debounce (quit, pilots).</summary>
        public bool SaveNow()
        {
            _saveDueTime = -1f;
            if (_store == null) return false;
            if (!_windowConfirmation.IsPending) return _store.Save(Settings);
            // An unconfirmed resolution must not survive a crash: write the last confirmed one instead.
            PlayerSettings onDisk = JsonUtility.FromJson<PlayerSettings>(JsonUtility.ToJson(Settings));
            _windowConfirmation.Previous.WriteTo(onDisk.Display);
            return _store.Save(onDisk);
        }

        private void CommitAudio()
        {
            ApplyAudio();
            ScheduleSave();
            Changed?.Invoke();
        }

        private void ScheduleSave()
        {
            if (_active) _saveDueTime = Time.unscaledTime + SaveDebounceSeconds;
        }

        /// <summary>Pushed, not read, like menu music: Tile must not depend on Settings (SystemsFolderCycleTests).</summary>
        private void ApplyWorld()
        {
            ClassicWallHeight.SetEnabled(_active && Settings.Display.ClassicWalls);
            // Same push for the hover hints (Selection must not depend on Settings); a server keeps the default.
            HoverHints.SetEnabled(!_active || Settings.Display.ShowHoverHints);
            AlternativeCameraControls.SetEnabled(_active && Settings.Display.AlternativeCamera);
        }

        private void ApplyAudio()
        {
            // Pushed, not read: Audio must not depend on Settings (SystemsFolderCycleTests).
            MenuMusicSubSystem.Enabled = Settings.Audio.MenuMusic;
            if (!_active) return;
            AudioMixer mixer = MainAudioMixer.Mixer;
            if (mixer == null)
            {
                Debug.LogWarning("[Settings] MainMixer not found in Resources; volume settings are not applied.");
                return;
            }

            PlayerAudioSettings audio = Settings.Audio;
            mixer.SetFloat(MainAudioMixer.MasterVolume, PlayerAudioMix.MasterDecibels(audio, _focused));
            // Mutes also cover any AudioSource that bypasses the mixer (no output group set).
            AudioListener.volume = PlayerAudioMix.IsMuted(audio, _focused) ? 0f : 1f;
            mixer.SetFloat(MainAudioMixer.MusicVolume, PlayerAudioMix.ToDecibels(audio.Music));
            mixer.SetFloat(MainAudioMixer.SfxVolume, PlayerAudioMix.ToDecibels(audio.Sfx));
            mixer.SetFloat(MainAudioMixer.AmbienceVolume, PlayerAudioMix.ToDecibels(audio.Ambience));
            mixer.SetFloat(MainAudioMixer.PersonalVolume, PlayerAudioMix.ToDecibels(audio.Personal));
        }

        /// <summary>FishNet sets its own frame rate each time a client or host connects, just before these events.</summary>
        private void HandleClientConnectionState(ClientConnectionStateArgs args) => _display.ApplyPacing(Settings.Display);

        private void HandleServerConnectionState(ServerConnectionStateArgs args) => _display.ApplyPacing(Settings.Display);

        private void HandleFocusChanged(bool focused)
        {
            _focused = focused;
            ApplyAudio();
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            if (_windowConfirmation.ShouldRevert(Time.unscaledTime)) RevertDisplayChange();
            if (_saveDueTime >= 0f && Time.unscaledTime >= _saveDueTime) SaveNow();
            _display.RefreshScreenScale();
        }
    }
}
