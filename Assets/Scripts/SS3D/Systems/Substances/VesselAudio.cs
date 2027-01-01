using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Substances
{
    /// <summary>The sounds vessels make, by their id in the Sounds database; credits in <c>Assets/Art/Sound/ATTRIBUTIONS.md</c>.</summary>
    internal static class VesselAudio
    {
        /// <summary>/tg/'s <c>open_soda</c> plays at 50 of 100.</summary>
        private const float CanOpenVolume = 0.5f;

        /// <summary>CanOpen1-3.ogg: a can's tab pulled, the hiss with it (/tg/ <c>sound/items/can/can_open1-3.ogg</c>).</summary>
        private static readonly string[] CanOpen =
        {
            "8ee6d81a724449679013bbe81cb6e7d5",
            "86dedc9ed4a7419280777c82345255e7",
            "f6fb6e8488a04e628bbb5eed481c8bce",
        };

        /// <summary>Server: everyone near hears a can opened at <paramref name="at"/>.</summary>
        public static void ServerPlayCanOpen(Vector3 at)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                string clip = CanOpen[Random.Range(0, CanOpen.Length)];
                audio.PlayAudioSource(AudioType.Sfx, clip, at, null, false, CanOpenVolume, SoundPitch.Vary(), 1f, 10f);
            }
        }
    }
}
