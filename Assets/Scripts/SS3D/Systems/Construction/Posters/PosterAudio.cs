using FishNet;
using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Construction.Posters
{
    /// <summary>Server-side playback of the poster sounds at a wall face.</summary>
    public static class PosterAudio
    {
        private const float Volume = 0.6f;
        private const float MaxRange = 12f;

        /// <summary>Server: /tg/ plays the unrolling sound once, as the hang begins.</summary>
        public static void ServerPlayHang(Vector3 position) => ServerPlay(PosterAudioTrackIds.Hang, position);

        public static void ServerPlayRip(Vector3 position) => ServerPlay(PosterAudioTrackIds.Rip, position);

        private static void ServerPlay(string clipId, Vector3 position)
        {
            if (InstanceFinder.IsServerStarted && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, clipId, position, null, false, Volume, Random.Range(0.95f, 1.05f), 1f,
                    MaxRange);
            }
        }
    }
}
