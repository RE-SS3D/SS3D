using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Health;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// /tg/station's melee sounds, the owner's Sound Bible picks (Melee &amp; bodies): each weapon's own hit sound, as
    /// /tg/'s item <c>hitsound</c> is, and the whoosh of a swing that connects with nothing. Server-side, at the target.
    /// </summary>
    public static class MeleeAudio
    {
        /// <summary>/tg/ <c>punch1-4.ogg</c>, its <c>punch</c> sound effect: an unarmed hit.</summary>
        public static readonly string[] Punch =
        {
            "3ba59cff250d426eb1550e776ff186b7", "9abd1d6a4224464f96aad6a22f097b41", "301ac44d34ea40ed97a4cfc64326f50e",
            "dffa86b077114c2b8375381fbf50f02a",
        };

        /// <summary>/tg/ <c>genhit1-3.ogg</c>, its <c>swing_hit</c> default: a blunt item (crowbar, anything improvised).</summary>
        public static readonly string[] BluntHit =
        {
            "9bf1997d46a044feb11c0809399c7f47", "d3cd4d8280ed403989a2074b20f715c4", "d36ec8085e6546abb6ee9d5c60af4911",
        };

        /// <summary>/tg/ <c>bladeslice.ogg</c>: a blade (hatchet, kitchen knife).</summary>
        public static readonly string[] BladeHit = { "8ef693426e8e475e857d4aa85589e6f7" };

        /// <summary>/tg/ <c>egloves.ogg</c>, the security baton's <c>on_stun_sound</c>: a stunning hit.</summary>
        public static readonly string[] StunHit = { "d706a7c5d56d4b99a94ed33d1182c5a7" };

        /// <summary>/tg/ <c>woodhit.ogg</c>, a plain baton's <c>on_stun_sound</c>: a hit that knocks someone down by its weight.</summary>
        public static readonly string[] WoodHit = { "0de3415e076f45882c97c0c81885dfe3" };

        /// <summary>/tg/ <c>batonextend.ogg</c>: a telescopic baton extended or collapsed.</summary>
        public const string BatonExtend = "dfcf81e88c98ba8682b186678460b05b";

        /// <summary>/tg/ <c>welder.ogg</c> and <c>welder2.ogg</c>, a lit welder's <c>hitsound</c>: a hit that only burns.</summary>
        public static readonly string[] BurnHit = { "d51c22cac1214820a6ccfe7c58a858c6", "32b7c24d52fa498abf7f8aa5ec1276dd" };

        /// <summary>/tg/ <c>punchmiss.ogg</c>: a swing that connects with nothing.</summary>
        public const string Miss = "4f274d3d93864b37b2b6bb4c3c09c641";

        /// <summary>
        /// /tg/'s <c>thudswoosh.ogg</c> for a shove: /tg/ plays its own <c>shove.ogg</c>, which isn't imported; this one is
        /// (helping someone up, <see cref="HealthAudioTrackIds.HelpUp"/>) and is the nearest.
        /// </summary>
        public const string Shove = HealthAudioTrackIds.HelpUp;

        private const float HitVolume = 0.75f;
        private const float MissVolume = 0.5f;
        private const float ShoveVolume = 0.6f;

        /// <summary>The clips a hit with <paramref name="profile"/> draws on: a stun, a burn, a blade, a fist or a blunt item.</summary>
        public static string[] HitClipsFor(MeleeWeaponProfile profile)
        {
            if (profile.KnockdownSeconds > 0f)
            {
                return profile.KnocksByBlow ? WoodHit : StunHit;
            }

            if (profile.BurnDamage > 0f && profile.BruteDamage <= 0f)
            {
                return BurnHit;
            }

            if (profile.BruteType == BruteType.Slash)
            {
                return BladeHit;
            }

            return profile.Unarmed ? Punch : BluntHit;
        }

        /// <summary>Server: the weapon's hit on a body, at the body.</summary>
        public static void ServerPlayHit(MeleeWeaponProfile profile, Vector3 position)
        {
            string[] clips = HitClipsFor(profile);
            Play(clips[Random.Range(0, clips.Length)], position, HitVolume);
        }

        /// <summary>Server: a shove, at what was shoved.</summary>
        public static void ServerPlayShove(Vector3 position) => Play(Shove, position, ShoveVolume);

        /// <summary>
        /// Server: a thrown item on a body, where it hit. /tg/ plays the item's own <c>hitsound</c>, or its <c>genhit.ogg</c>
        /// or <c>throwtap.ogg</c>, neither of which is imported; the blunt hits are the nearest.
        /// </summary>
        public static void ServerPlayThrownHit(Vector3 position, float volume) =>
            Play(BluntHit[Random.Range(0, BluntHit.Length)], position, volume);

        /// <summary>Server: a swing that landed on nothing, at the swinging hand.</summary>
        public static void ServerPlayMiss(Vector3 position) => Play(Miss, position, MissVolume);

        private static void Play(string clipId, Vector3 position, float volume)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, clipId, position, null, false, volume, SoundPitch.Vary());
            }
        }
    }
}
