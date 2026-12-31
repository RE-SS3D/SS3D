using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Settings;
using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace SS3D.Systems.Comms.StationVoice
{
    /// <summary>
    /// Client: the station AI's voice, which reads announcements out loud (comms.md §8). Only the text crosses the
    /// network; each player's own machine speaks it, with the model in <c>persistentDataPath/StationVoiceModel</c>.
    /// Without that model, or with the setting off, announcements sound as they always did.
    /// </summary>
    [ProcessScoped("text-to-speech service, process-wide")]
    public sealed class StationVoiceSubSystem : SubSystem
    {
        private StationVoiceSynthesizer _synthesizer;
        private PlayerSettingsSubSystem _settings;
        private bool _loading;

        /// <summary>Whether the voice's model is on this machine; without it the station doesn't speak.</summary>
        public bool IsModelInstalled { get; private set; }

        private bool IsOn => IsModelInstalled && _settings != null && _settings.Settings.Voice.StationVoice;

        /// <summary>Starts speaking a line in the background, or returns null when the voice is off. Never throws; a failed line is empty.</summary>
        public Task<(float[] Samples, int Rate)> Prepare(string text) => IsOn && !string.IsNullOrWhiteSpace(text) ? Speak(text) : null;

        protected override void OnAwake()
        {
            base.OnAwake();
            _synthesizer = new StationVoiceSynthesizer(Path.Combine(UnityEngine.Application.persistentDataPath, "StationVoiceModel"));
            IsModelInstalled = _synthesizer.IsInstalled;
        }

        protected override void OnDestroyed()
        {
            // Off the main thread: it waits for a line that is still being spoken.
            StationVoiceSynthesizer synthesizer = _synthesizer;
            Task.Run(synthesizer.Dispose);
            base.OnDestroyed();
        }

        private void Update()
        {
            if (_settings == null && !SubSystems.TryGet(out _settings)) return;
            if (_loading || !IsOn) return;

            _loading = true;
            Load();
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
                (float[] samples, int rate) = await _synthesizer.SpeakAsync(text);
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
