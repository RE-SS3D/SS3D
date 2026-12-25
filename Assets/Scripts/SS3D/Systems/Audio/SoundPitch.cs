using UnityEngine;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// /tg/station's pitch variation: a sound played with its <c>vary</c> flag gets a random playback frequency
    /// (<c>get_rand_frequency</c>, 32000 to 55000 Hz), so the same clip never sounds quite the same twice.
    /// </summary>
    public static class SoundPitch
    {
        /// <summary>The sample rate /tg/'s frequencies are relative to, a clip's normal pitch.</summary>
        private const float NormalFrequency = 44100f;
        private const float LowestFrequency = 32000f;
        private const float HighestFrequency = 55000f;

        /// <summary>/tg/'s <c>MIN_EMOTE_PITCH</c> and <c>MAX_EMOTE_PITCH</c>.</summary>
        private const float LowestVoiceFrequency = 40000f;
        private const float HighestVoiceFrequency = 48000f;

        /// <summary>A pitch for one play of a one-shot sound, about 0.73 to 1.25. Draw it once and send it, so every client hears the same.</summary>
        public static float Vary() => Random.Range(LowestFrequency, HighestFrequency) / NormalFrequency;

        /// <summary>A pitch for one play of a voice (a scream, a gasp, a groan), about 0.91 to 1.09: /tg/ keeps emotes nearer their own pitch.</summary>
        public static float VaryVoice() => Random.Range(LowestVoiceFrequency, HighestVoiceFrequency) / NormalFrequency;
    }
}
