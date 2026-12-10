using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Comms.Voice
{
    /// <summary>One microphone, on or off: what it hears now, and everything it heard since <see cref="TurnOn"/>.</summary>
    public sealed class VoiceMicrophone
    {
        private const int WantedRate = 16000;
        private const float LevelGain = 5f;

        private readonly float[] _window = new float[1024];
        private AudioClip _clip;
        private string _device;
        private string _name;
        private int _seconds;
        private int _from;

        /// <summary>Turning it on or off holds up a frame (about 25 ms), so it's worth leaving on between two lines.</summary>
        public bool IsOn => _clip != null;

        public int SampleRate => _clip != null ? _clip.frequency : 0;

        /// <summary>The microphones a player can pick; <see cref="Choices"/> says which names that leaves out.</summary>
        public static IReadOnlyList<string> Available => Choices(Microphone.devices);

        /// <summary>
        /// Drops what isn't a microphone: Linux lists every speaker's "Monitor of", which records the game itself, and a
        /// name for the system default, which the settings list on their own.
        /// </summary>
        public static IReadOnlyList<string> Choices(IEnumerable<string> devices) => devices
            .Where(d => !d.StartsWith("Monitor of ", StringComparison.OrdinalIgnoreCase)
                && !d.Equals("Default Input Device", StringComparison.OrdinalIgnoreCase))
            .Distinct().ToList();

        /// <param name="name">The player's pick; the system default when it is empty or not connected.</param>
        /// <param name="seconds">How much it remembers; past that the oldest is lost.</param>
        public bool TurnOn(string name, int seconds)
        {
            if (_clip != null && _name == name && _seconds == seconds && Microphone.IsRecording(_device))
            {
                _from = Microphone.GetPosition(_device);
                return true;
            }

            TurnOff();
            _name = name;
            _seconds = seconds;
            _from = 0;
            if (Microphone.devices.Length == 0) return false;

            _device = !string.IsNullOrEmpty(name) && Microphone.devices.Contains(name) ? name : null;
            Microphone.GetDeviceCaps(_device, out int min, out int max);
            int rate = max == 0 ? WantedRate : Mathf.Clamp(WantedRate, min, max);
            _clip = Microphone.Start(_device, true, seconds, rate);
            return _clip != null;
        }

        public void TurnOff()
        {
            if (_clip == null) return;

            Microphone.End(_device);
            UnityEngine.Object.Destroy(_clip);
            _clip = null;
        }

        /// <summary>How loud the last moment was, 0 to 1.</summary>
        public float Level()
        {
            if (_clip == null) return 0f;

            // GetData wraps around the end of the clip, as the recording does.
            int start = Span(_window.Length, Microphone.GetPosition(_device), _clip.samples);
            if (!_clip.GetData(_window, start)) return 0f;

            float sum = 0f;
            foreach (float sample in _window) sum += sample * sample;
            return Mathf.Clamp01(Mathf.Sqrt(sum / _window.Length) * LevelGain);
        }

        /// <summary>How far it is from one place in a looping recording to a later one.</summary>
        public static int Span(int from, int to, int length) => (((to - from) % length) + length) % length;

        /// <summary>Everything heard since <see cref="TurnOn"/>, as one channel.</summary>
        public float[] Read()
        {
            if (_clip == null) return Array.Empty<float>();

            int frames = Span(_from, Microphone.GetPosition(_device), _clip.samples);
            int channels = _clip.channels;
            float[] raw = new float[frames * channels];
            if (frames == 0 || !_clip.GetData(raw, _from)) return Array.Empty<float>();
            if (channels == 1) return raw;

            float[] mono = new float[frames];
            for (int i = 0; i < raw.Length; i++) mono[i / channels] += raw[i] / channels;
            return mono;
        }
    }
}
