using System.Collections;
using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: what a body's mouth sounds like as it eats, drinks and gets full (hunger.md §3–§4), and as it coughs, everyone
    /// near hearing the same. Each sound is a random one of its set: a new recording needs registering and its id adding to the set.
    /// </summary>
    public static class MouthAudio
    {
        /// <summary>Seconds after the bite that filled the body: its chewing is over by then.</summary>
        private const float BurpSeconds = 2f;

        private const float MouthHeight = 1.5f;
        private const float FullVolumeMetres = 1f;
        private const float SilentMetres = 12f;

        /// <summary>SS3D-Art's <c>Eat1-2.ogg</c>.</summary>
        public static readonly string[] Eat = { "bfe7d0b83e76b3749a90e5f3b9642087", "bea8762203a752c42bbdc854bc8f516b" };

        /// <summary>SS3D-Art's <c>Drink.ogg</c>.</summary>
        public static readonly string[] Drink = { "3b31b038d5ef1f0458ee365246535406" };

        /// <summary>SS3D-Art's <c>Burp1-3.wav</c>.</summary>
        public static readonly string[] Burp =
        {
            "b804df1948194e846af323613b5fc4e6", "3fa5601174478c343b75b068d5a5bc2f", "dfdfbf5b72413a44bb5ab571cff724b0",
        };

        /// <summary>SS3D-Art's <c>Cough1-4</c>.</summary>
        public static readonly string[] Cough =
        {
            "791ab8e71b2c2d5428b3b57e187774f0", "9b24b233c624e424fa6cf5d1bf779b99", "067c57ace596da3429caee50a330b686", "15d76b590a5512f49b16f5c3d9ff232f",
        };

        /// <summary>Seconds of near silence a recording opens with, skipped so that it is heard as the gesture starts.</summary>
        private static float LeadIn(string clip) => clip switch
        {
            "bfe7d0b83e76b3749a90e5f3b9642087" => 0.2f,
            "bea8762203a752c42bbdc854bc8f516b" => 0.15f,
            "3b31b038d5ef1f0458ee365246535406" => 0.3f,
            _ => 0f,
        };

        /// <summary>A bite <paramref name="body"/> took, from the start of its gesture: later leaves a silent moment (owner, 2026-12-24).</summary>
        public static void PlayEat(MonoBehaviour body) => Play(body, Eat, 0f, 0.7f);

        /// <summary>A gulp <paramref name="body"/> took, from the start of its gesture as a bite is.</summary>
        public static void PlayDrink(MonoBehaviour body) => Play(body, Drink, 0f, 0.7f);

        /// <summary><paramref name="body"/> ate until full.</summary>
        public static void PlayBurp(MonoBehaviour body) => Play(body, Burp, BurpSeconds, 0.6f);

        /// <summary>One cough of <paramref name="body"/>'s, from smoke or for want of it.</summary>
        public static void PlayCough(MonoBehaviour body) => Play(body, Cough, 0f, 0.6f);

        private static void Play(MonoBehaviour body, string[] clips, float delay, float volume)
        {
            AudioSubSystem audio = SubSystems.GetOrNull<AudioSubSystem>();
            if (audio != null && body.isActiveAndEnabled)
            {
                body.StartCoroutine(PlayAfter(audio, body.transform, clips, delay, volume));
            }
        }

        // On the body, so a body that is gone by then makes no sound.
        private static IEnumerator PlayAfter(AudioSubSystem audio, Transform body, string[] clips, float delay, float volume)
        {
            if (delay > 0f)
            {
                yield return new WaitForSeconds(delay);
            }

            if (audio != null)
            {
                string clip = clips[Random.Range(0, clips.Length)];
                audio.PlayAudioSource(AudioType.Sfx, clip, body.position + (body.up * MouthHeight),
                    null, false, volume, Random.Range(0.95f, 1.05f), FullVolumeMetres, SilentMetres, LeadIn(clip));
            }
        }
    }
}
