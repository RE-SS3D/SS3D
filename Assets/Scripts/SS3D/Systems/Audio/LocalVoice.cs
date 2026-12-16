using UnityEngine;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// One client-local positional voice under a body: a 3D SFX <see cref="AudioSource"/> with its own occlusion, moved to
    /// each sound's point and played there. Body sounds that every peer works out for itself (footfalls, ragdoll thuds) make
    /// theirs here, so each sound has its own voice and never cuts off another.
    /// </summary>
    public sealed class LocalVoice
    {
        private LocalVoice(AudioSource source, AudioSourceOcclusion occlusion)
        {
            Source = source;
            Occlusion = occlusion;
        }

        public AudioSource Source { get; }

        public AudioSourceOcclusion Occlusion { get; }

        /// <summary>A new voice on a child of <paramref name="parent"/> named <paramref name="name"/>, heard out to <paramref name="maxDistance"/>.</summary>
        public static LocalVoice Create(string name, Transform parent, float minDistance, float maxDistance)
        {
            GameObject host = new(name);
            host.transform.SetParent(parent, false);
            AudioSource source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.dopplerLevel = 0f;
            source.outputAudioMixerGroup = MainAudioMixer.FindGroup(MainAudioMixer.SfxGroup);
            return new LocalVoice(source, host.AddComponent<AudioSourceOcclusion>());
        }

        /// <summary>Plays <paramref name="clip"/> at <paramref name="point"/>, occluded from there, at <paramref name="volume"/>.</summary>
        public void Play(AudioClip clip, Vector3 point, float volume)
        {
            Source.transform.position = point;
            Source.clip = clip;
            Occlusion.PrepareSettled(volume);
            Source.Play();
        }
    }
}
