using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Comms.UI;
using SS3D.Systems.Inputs;
using SS3D.Systems.Settings;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Comms.Voice
{
    /// <summary>
    /// Hold the Voice Typing key and speak; on release the words go to the compose box, for the player to check, or
    /// straight into chat (<see cref="PlayerVoiceSettings"/>). Everything runs on this machine; the model is fetched
    /// once into <c>persistentDataPath/VoiceModel</c> (<see cref="VoiceModelDownload"/>).
    /// </summary>
    [ProcessScoped("speech-to-text service, process-wide")]
    public sealed class VoiceTypingSubSystem : SubSystem
    {
        private const int MaxSeconds = 20;
        private const int TestSeconds = 15;
        private const float MinHoldSeconds = 0.3f;
        /// <summary>People let go on the last syllable, so recording runs on a moment after release.</summary>
        private const float TailSeconds = 0.25f;
        /// <summary>How long the microphone stays on for a next line, which then needn't wait for it.</summary>
        private const float KeepOnSeconds = 8f;
        private const float BrokenSeconds = 3f;
        private const float SilenceLevel = 0.01f;

        private readonly VoiceMicrophone _microphone = new();
        private VoiceTranscriber _transcriber;
        private InputSubSystem _input;
        private PlayerSettingsSubSystem _settings;
        private float _startedAt;
        private float _releasedAt = -1f;
        private float _worstFrame;
        private double _micStartMs;
        private float _turnOffAt;
        private float _brokenUntil;
        private bool _recording;
        private bool _busy;
        private Exception _loggedDownloadError;
        private IInputHandle _tabTaken;

        /// <summary>Whether the speech model is on this machine; without it voice typing does nothing.</summary>
        public bool IsModelInstalled => _transcriber.IsInstalled;

        /// <summary>Gets the speech model; the settings start it and show how far it is.</summary>
        public VoiceModelDownload ModelDownload { get; private set; }

        /// <summary>Why it last didn't work, for the player; null when it did.</summary>
        public string Problem { get; private set; }

        /// <summary>The settings' microphone test is running.</summary>
        public bool IsTesting { get; private set; }

        /// <summary>How loud the tested microphone is, 0 to 1.</summary>
        public float TestLevel => IsTesting ? _microphone.Level() : 0f;

        private PlayerVoiceSettings Settings => _settings.Settings.Voice;

        private static LocalSpeechBubbleController Bubbles =>
            SceneRegistry<LocalSpeechBubbleController>.Count > 0 ? SceneRegistry<LocalSpeechBubbleController>.All[0] : null;

        /// <summary>Turns the picked microphone on so the settings can show its level; off by itself after a while.</summary>
        public bool StartTest()
        {
            if (_recording || _busy || _settings == null) return false;

            IsTesting = _microphone.TurnOn(Settings.Microphone, 1);
            _startedAt = Time.unscaledTime;
            return IsTesting;
        }

        public void StopTest()
        {
            if (!IsTesting) return;

            _microphone.TurnOff();
            IsTesting = false;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            string folder = Path.Combine(UnityEngine.Application.persistentDataPath, "VoiceModel");
            _transcriber = new VoiceTranscriber(folder);
            ModelDownload = new VoiceModelDownload(folder);
        }

        protected override void OnDestroyed()
        {
            _microphone.TurnOff();
            ReleaseTab();
            IsTesting = false;
            Show(null);
            ModelDownload.Dispose();
            _transcriber.Dispose();
            base.OnDestroyed();
        }

        private void Update()
        {
            if (_recording || _busy) _worstFrame = Mathf.Max(_worstFrame, Time.unscaledDeltaTime);

            LogDownloadError();
            if (_settings == null && !SubSystems.TryGet(out _settings)) return;
            if (_input == null && !SubSystems.TryGet(out _input)) return;

            if (IsTesting && Time.unscaledTime - _startedAt >= TestSeconds) StopTest();

            if (!_recording)
            {
                if (!_busy && _brokenUntil > 0f && Time.unscaledTime >= _brokenUntil)
                {
                    _brokenUntil = 0f;
                    Show(null);
                }

                bool idle = _microphone.IsOn && !IsTesting;
                if (idle && (Time.unscaledTime >= _turnOffAt || !Settings.Enabled)) _microphone.TurnOff();
                if (!_busy && Settings.Enabled && _input.VoiceType.WasPressedThisFrame()) StartRecording();
                return;
            }

            // Something took the keyboard (a menu, the console): drop what was said.
            if (!_input.VoiceType.enabled)
            {
                StopRecording();
                Show(null);
                return;
            }

            Show(_releasedAt < 0f ? _microphone.Level() : VoiceTypingChip.Thinking);
            CycleChannelOnTab();
            if (_releasedAt < 0f && !_input.VoiceType.IsPressed()) _releasedAt = Time.unscaledTime;

            if (_releasedAt >= 0f && Time.unscaledTime - _releasedAt >= TailSeconds
                || Time.unscaledTime - _startedAt >= MaxSeconds)
            {
                FinishRecording();
            }
        }

        /// <summary>Tab and Shift + Tab, read from the keyboard as the compose box does; Alt + Tab leaves the game.</summary>
        private static void CycleChannelOnTab()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.tabKey.wasPressedThisFrame || keyboard.altKey.isPressed || Bubbles == null) return;

            Bubbles.CycleVoiceChannel(outOfCharacter: keyboard.shiftKey.isPressed);
        }

        private void StopRecording()
        {
            _recording = false;
            _turnOffAt = Time.unscaledTime + KeepOnSeconds;
            ReleaseTab();
        }

        private void ReleaseTab()
        {
            _tabTaken?.Dispose();
            _tabTaken = null;
        }

        private void StartRecording()
        {
            StopTest();
            if (!IsModelInstalled)
            {
                Log.Warning(this, "Voice typing: no speech model in persistentDataPath/VoiceModel", Logs.ClientOnly);
                // The settings ask for the download by themselves.
                Break(null);
                return;
            }

            Stopwatch watch = Stopwatch.StartNew();
            if (!_microphone.TurnOn(Settings.Microphone, MaxSeconds + 1))
            {
                Log.Warning(this, "Voice typing: no microphone would start", Logs.ClientOnly);
                Break("No microphone would start. Is one plugged in, and may SS3D use it?");
                return;
            }

            _recording = true;
            Problem = null;
            _brokenUntil = 0f;
            _micStartMs = watch.Elapsed.TotalMilliseconds;
            _startedAt = Time.unscaledTime;
            _releasedAt = -1f;
            _worstFrame = 0f;
            // Tab picks the channel meanwhile, as it does in the compose box, instead of the round summary.
            _tabTaken = _input.SuppressAction(_input.ToggleRoundSummary);
            if (Bubbles != null) Bubbles.BeginVoice();
            Show(0f);
            Forget(_transcriber.LoadAsync());
        }

        private async void FinishRecording()
        {
            float held = (_releasedAt < 0f ? Time.unscaledTime : _releasedAt) - _startedAt;
            Stopwatch watch = Stopwatch.StartNew();
            int rate = _microphone.SampleRate;
            float[] samples = _microphone.Read();
            StopRecording();
            double readMs = watch.Elapsed.TotalMilliseconds;
            float loudest = Loudest(samples);

            if (held < MinHoldSeconds || loudest < SilenceLevel)
            {
                Log.Information(this, "Voice typing: nothing heard (held {held:F2} s, loudest {loudest:F3})", Logs.ClientOnly, held, loudest);
                Show(null);
                return;
            }

            _busy = true;
            bool broken = false;
            Show(VoiceTypingChip.Thinking);
            try
            {
                watch.Restart();
                string heard = await _transcriber.TranscribeAsync(samples, rate);
                double transcribeMs = watch.Elapsed.TotalMilliseconds;
                if (this == null) return;

                string text = VoiceTextFixes.Apply(heard);
                Log.Information(this,
                    "Voice typing: {seconds:F1} s at {rate} Hz, loudest {loudest:F2}; mic start {start:F1} ms, read {read:F1} ms, transcribe {transcribe:F0} ms, worst frame {worst:F1} ms",
                    Logs.ClientOnly, (float)samples.Length / rate, rate, loudest, _micStartMs, readMs, transcribeMs, _worstFrame * 1000f);

                // A menu may have opened meanwhile; then the line is dropped, not typed into it.
                if (text.Length > 0 && _input.VoiceType.enabled && Bubbles != null) Bubbles.ComposeWith(text, Settings.SendOnRelease);
            }
            catch (Exception exception)
            {
                Log.Error(this, exception, "Voice typing failed", Logs.ClientOnly);
                broken = true;
            }
            finally
            {
                _busy = false;
                Show(null);
            }

            if (broken && this != null) Break("Voice typing doesn’t work on this computer. Please report it (F8).");
        }

        /// <summary>Tells the player it didn't work: the chip for a moment, and the settings until it does.</summary>
        private void Break(string problem)
        {
            Problem = problem;
            _brokenUntil = Time.unscaledTime + BrokenSeconds;
            Show(VoiceTypingChip.Broken);
        }

        private void LogDownloadError()
        {
            Exception error = ModelDownload.Error;
            if (error == _loggedDownloadError) return;

            _loggedDownloadError = error;
            if (error != null) Log.Warning(this, error, "Voice typing: the speech model didn't download", Logs.ClientOnly);
        }

        private static float Loudest(float[] samples)
        {
            float loudest = 0f;
            foreach (float sample in samples) loudest = Mathf.Max(loudest, Mathf.Abs(sample));
            return loudest;
        }

        private async void Forget(Task task)
        {
            try
            {
                await task;
            }
            catch (Exception exception)
            {
                Log.Error(this, exception, "Voice typing: the speech model failed to load", Logs.ClientOnly);
            }
        }

        /// <summary>The chip over the player's head: a voice level, <see cref="VoiceTypingChip.Thinking"/>, or null to hide it.</summary>
        private static void Show(float? level)
        {
            if (Bubbles != null) Bubbles.VoiceLevel = level;
        }
    }
}
