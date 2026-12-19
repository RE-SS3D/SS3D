using FishNet;
using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Construction.Posters
{
    /// <summary>Server-side playback of the poster rip at a wall face. Hanging is silent.</summary>
    public static class PosterAudio
    {
        private const float Volume = 0.6f;
        private const float MaxRange = 12f;

        /// <summary>Server: /tg/'s tearing sound, as a poster is ripped down.</summary>
        public static void ServerPlayRip(Vector3 position)
        {
            if (InstanceFinder.IsServerStarted && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, PosterAudioTrackIds.Rip, position, null, false, Volume,
                    Random.Range(0.95f, 1.05f), 1f, MaxRange);
            }
        }
    }
}
