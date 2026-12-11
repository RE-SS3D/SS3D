using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Cleaning
{
    /// <summary>The wet sounds of cleaning and mess, by their id in the Sounds database (registered by JanitorPrefabSetup).</summary>
    internal static class CleaningSounds
    {
        /// <summary>Slosh.ogg: a mop into a bucket, or over a floor (/tg/ <c>sound/effects/slosh.ogg</c>).</summary>
        public const string Slosh = "16296956290847d08910e1853a81153e";

        /// <summary>SinkFaucet.ogg: a tap running (/tg/ <c>sound/machines/sink-faucet.ogg</c>).</summary>
        public const string Faucet = "796ddb1a26b440868b7f926ca039bd92";

        /// <summary>Splash.ogg: a container's worth hitting the floor (/tg/ <c>sound/effects/splash.ogg</c>).</summary>
        public const string Splash = "7f4c83fdc9b4475dab8e156db6e5c728";

        /// <summary>Pour.ogg: a thin stream onto the floor (/tg/ <c>sound/effects/liquid_pour/liquid_pour1.ogg</c>).</summary>
        public const string Pour = "1d9a566df1514c918c38e22d08d38cfd";

        /// <summary>Splat.ogg: someone throwing up, as /tg/ plays (registered by the banana recipe).</summary>
        public const string Splat = "bbc50505d2224753aabe5f1dc915dcb1";

        /// <summary>Server: everyone near hears it, never quite the same twice.</summary>
        public static void ServerPlay(string sound, Vector3 at, NetworkObject source, float volume, float pitch = 1f)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, sound, at, source, false, volume, pitch * Random.Range(0.92f, 1.08f), 1f, 12f);
            }
        }
    }
}
