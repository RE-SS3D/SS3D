using FishNet;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity.Events;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// /tg/'s <c>do_sparks</c>: a crackle, and heat that can set plasma alight (<see cref="ServerSparked"/>, which
    /// atmospherics listens to). Callers draw their own spark particles.
    /// </summary>
    public static class Sparks
    {
        /// <summary>/tg/ sparks: <c>hotspot_expose(1000, 100)</c>.</summary>
        public const float Temperature = 1000f;

        /// <summary>/tg/ <c>sound/effects/sparks/sparks1–4.ogg</c> (<c>/datum/sound_effect/sparks</c>); one plays at random.</summary>
        public static readonly string[] SoundIds =
        {
            "4b36754aec3f4ad4afe3f2e6ecb51408",
            "874500d2c5d547f88cb670e0053e3074",
            "fef159e0f1b34399bd214ef03312801e",
            "b8e3d37b0e3d4fa8abbb101c0adecab7",
        };

        /// <summary>Server: a spark at <paramref name="position"/>, as loud as /tg/'s (full volume, short range).</summary>
        public static void ServerEmit(Vector3 position, object sender)
        {
            if (!InstanceFinder.IsServerStarted)
            {
                return;
            }

            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                string clip = SoundIds[Random.Range(0, SoundIds.Length)];
                audio.PlayAudioSource(AudioType.Sfx, clip, position, null, false, 0.8f, Random.Range(0.92f, 1.08f), 1f, 12f);
            }

            new ServerSparked(position, Temperature).Invoke(sender);
        }
    }
}
