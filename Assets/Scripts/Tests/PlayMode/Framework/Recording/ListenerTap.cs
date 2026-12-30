using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SS3D.Tests.Recording
{
    /// <summary>
    /// Copies everything the game plays, as the AudioListener it sits on hears it: the mixed sound after every mixer group,
    /// and nothing else the computer plays. Stamped with the same clock as the picture.
    /// </summary>
    [RequireComponent(typeof(AudioListener))]
    public sealed class ListenerTap : MonoBehaviour
    {
        private readonly object _gate = new();
        private readonly List<float> _samples = new();
        private Stopwatch _clock;
        private double _firstBlockAt = -1;
        private int _channels = 2;

        /// <summary>Starts a new recording, timed by <paramref name="clock"/>.</summary>
        public void Begin(Stopwatch clock)
        {
            lock (_gate)
            {
                _samples.Clear();
                _firstBlockAt = -1;
                _clock = clock;
            }
        }

        /// <summary>
        /// Stops, and returns exactly <paramref name="seconds"/> of sound from the clock's zero. <paramref name="missing"/> is
        /// how many seconds the audio thread fell short of that: more than a block or two means sound was lost.
        /// </summary>
        public float[] End(double seconds, int sampleRate, out int channels, out double missing)
        {
            lock (_gate)
            {
                _clock = null;
                channels = _channels;
                int length = (int)(seconds * sampleRate) * channels;
                int lead = _firstBlockAt < 0 ? length : (int)(_firstBlockAt * sampleRate) * channels;
                missing = (length - lead - _samples.Count) / (double)(channels * sampleRate);
                float[] result = new float[length];
                int count = Mathf.Clamp(length - lead, 0, _samples.Count);
                if (count > 0)
                {
                    _samples.CopyTo(0, result, lead, count);
                }

                return result;
            }
        }

        // The audio thread, once per DSP block, with the listener's finished mix.
        private void OnAudioFilterRead(float[] data, int channels)
        {
            lock (_gate)
            {
                if (_clock == null)
                {
                    return;
                }

                if (_firstBlockAt < 0)
                {
                    _firstBlockAt = _clock.Elapsed.TotalSeconds;
                    _channels = channels;
                }

                _samples.AddRange(data);
            }
        }
    }
}
