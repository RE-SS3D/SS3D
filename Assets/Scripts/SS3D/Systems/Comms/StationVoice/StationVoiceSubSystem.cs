using SS3D.Application;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Audio;
using SS3D.Systems.Comms.Voice;
using SS3D.Systems.Settings;
using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace SS3D.Systems.Comms.StationVoice
{
    /// <summary>
    /// Client: the station AI's voice, which reads announcements out loud (comms.md §8). Only the text crosses the
    /// network; each player's own machine speaks it, on threads of its own, with the model in
    /// <c>persistentDataPath/StationVoiceModel</c>, which downloads once, by itself (<see cref="FetchOnce"/>), unless the player turned the voice off.
    /// Without that model, or with the setting off, announcements sound as they always did.
    /// </summary>
    [ProcessScoped("text-to-speech service, process-wide")]
    public sealed class StationVoiceSubSystem : SubSystem
    {
        public const int ModelMegabytes = 126;
        private const string ModelUrl = "https://github.com/SpaceStation3D/SS3D/releases/download/station-voice-1/ss3d-station-voice-1.zip";
        private const string ModelSha256 = "938645f173f7a792d1d99253992d0154bea799436378330ee3469930939b3a0b";

        private StationVoiceSynthesizer _synthesizer;
        private Exception _loggedDownloadError;
        private bool _wasDownloading;
        private PlayerSettingsSubSystem _settings;
        private bool _loading;
        private bool _hasFetched;
        private bool _isAutomated;
        private Task<(float[] Samples, int Rate)> _sample;
        private AudioSource _sampleSource;

        private const string SampleText = "Good morning. All systems are working. I will be watching.";

        /// <summary>Whether the voice's model is on this machine; without it the station doesn't speak.</summary>
        public bool IsModelInstalled { get; private set; }

        /// <summary>Gets the voice; the settings start it and show how far it is.</summary>
        public VoiceModelDownload ModelDownload { get; private set; }

        /// <summary>The voice's licence, with the rules its users agree to.</summary>
        public static string LicencePath => Path.Combine(UnityEngine.Application.streamingAssetsPath, "Licenses/StationVoice/MODEL-LICENSE.txt");

        public static void OpenLicence() => UnityEngine.Application.OpenURL(new Uri(LicencePath).AbsoluteUri);

        /// <summary>Whether <see cref="FetchOnce"/> would start the download now.</summary>
        public bool WillFetch => !_isAutomated && !_hasFetched && !IsModelInstalled && !PlayerSettingsSubSystem.IsHeadless
            && _settings != null && _settings.Settings.Voice.StationVoice;

        /// <summary>
        /// Starts the download for a player who agreed to play with an AI and left its voice on. Once per launch: a download
        /// that failed waits for the next one, or for "Try again" in the settings.
        /// </summary>
        public void FetchOnce()
        {
            if (!WillFetch) return;
            _hasFetched = true;
            ModelDownload.Start();
        }

        /// <summary>Not in an automated run: loading the model and speaking loads the CPU, and nobody wants to hear it.</summary>
        private bool IsOn => !_isAutomated && IsModelInstalled && _settings != null && _settings.Settings.Voice.StationVoice;

        private StationVoiceStyle Style => _settings.Settings.Voice.StationVoiceStyle;

        /// <summary>The settings' "Hear it": a line in the picked style, to this player alone. Again restarts it.</summary>
        public void PlaySample() => _sample = Prepare(SampleText);

        /// <summary>Starts speaking a line in the background, or returns null when the voice is off. Never throws; a failed line is empty.</summary>
        public Task<(float[] Samples, int Rate)> Prepare(string text) => IsOn && !string.IsNullOrWhiteSpace(text) ? Speak(text) : null;

        /// <summary>The same, sentence by sentence, for a line that should begin as soon as it can.</summary>
        public StationVoiceLine PrepareInParts(string text) => IsOn && !string.IsNullOrWhiteSpace(text) ? _synthesizer.SpeakInParts(text, Style) : null;

        /// <summary>For a line that came out without all of its sound.</summary>
        public void Report(Exception error) => Log.Error(this, error, "Station voice: a line failed", Logs.ClientOnly);

        protected override void OnAwake()
        {
            base.OnAwake();
            string folder = Path.Combine(UnityEngine.Application.persistentDataPath, "StationVoiceModel");
            _synthesizer = new StationVoiceSynthesizer(folder);
            ModelDownload = new VoiceModelDownload(folder, ModelUrl, ModelSha256);
            IsModelInstalled = _synthesizer.IsInstalled;
            _isAutomated = AutomatedRun.IsActive;
        }

        protected override void OnDestroyed()
        {
            ModelDownload.Dispose();
            // Off the main thread: it waits for a line that is still being spoken.
            StationVoiceSynthesizer synthesizer = _synthesizer;
            Task.Run(synthesizer.Dispose);
            base.OnDestroyed();
        }

        private void Update()
        {
            FollowDownload();
            FollowSample();
            if (_settings == null && !SubSystems.TryGet(out _settings)) return;
            if (_loading || !IsOn) return;

            _loading = true;
            Load();
        }

        private void FollowDownload()
        {
            if (_wasDownloading && !ModelDownload.IsRunning) IsModelInstalled = _synthesizer.IsInstalled;
            _wasDownloading = ModelDownload.IsRunning;
            if (ModelDownload.Error == _loggedDownloadError) return;
            _loggedDownloadError = ModelDownload.Error;
            if (_loggedDownloadError != null) Log.Warning(this, _loggedDownloadError, "Station voice: the voice didn't download", Logs.ClientOnly);
        }

        private void FollowSample()
        {
            if (_sample is not { IsCompleted: true }) return;

            (float[] samples, int rate) = _sample.Result;
            _sample = null;
            if (samples.Length == 0) return;

            if (_sampleSource == null)
            {
                _sampleSource = gameObject.AddComponent<AudioSource>();
                _sampleSource.spatialBlend = 0f;
                _sampleSource.outputAudioMixerGroup = MainAudioMixer.FindGroup(MainAudioMixer.PersonalGroup);
            }

            AudioClip clip = AudioClip.Create("StationVoiceSample", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            _sampleSource.Stop();
            _sampleSource.PlayOneShot(clip);
            Destroy(clip, clip.length + 1f);
        }

        private async void Load()
        {
            try
            {
                await _synthesizer.LoadAsync();
            }
            catch (Exception exception)
            {
                Log.Error(this, exception, "Station voice: the model failed to load", Logs.ClientOnly);
            }
        }

        private async Task<(float[] Samples, int Rate)> Speak(string text)
        {
            float started = Time.realtimeSinceStartup;
            try
            {
                (float[] samples, int rate) = await _synthesizer.SpeakAsync(text, Style);
                Log.Information(this, "Station voice: {length} characters ready in {seconds:F2} s", Logs.ClientOnly, text.Length,
                    Time.realtimeSinceStartup - started);
                return (samples, rate);
            }
            catch (Exception exception)
            {
                Log.Error(this, exception, "Station voice: a line failed", Logs.ClientOnly);
                return (Array.Empty<float>(), 0);
            }
        }
    }
}
