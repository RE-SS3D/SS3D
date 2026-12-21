#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Floor liquid's own sounds, each client's as its look is, so nothing is sent. A foot landing in a puddle splashes, lower
    /// and louder the deeper it wades (/tg/'s footsteps in water, which its wading plays too), over the footfall through
    /// <see cref="FootstepAudio.Underfoot"/>. Liquid thrown or spilled splashes down where and when its drops land, and dents
    /// deep liquid there (<see cref="FloorLiquidStir.Dent"/>).
    /// </summary>
    public static class FloorLiquidAudio
    {
        /// <summary>/tg/ <c>sound/effects/footstep/water/water1.ogg</c>–<c>water4.ogg</c>: its footsteps in water.</summary>
        public const string Step1 = "0c9e4c95729590c429975328911c9700";

        public const string Step2 = "1cf0218259c8af642b48195413077bb7";
        public const string Step3 = "62357f31969cbec448c8664bb432791c";
        public const string Step4 = "77c1f4dbfd8c86145bc35539f04b2afa";

        /// <summary>Splash.ogg: a container's worth hitting the floor (/tg/ <c>sound/effects/splash.ogg</c>).</summary>
        public const string Splash = "7f4c83fdc9b4475dab8e156db6e5c728";

        // Wet litres on a tile a step splashes in: a puddle, not the film at its edge (a gib's pool squishes from as much).
        private const float PuddleLitres = 0.5f;

        // Metres of level over the film a foot wades in from (where it stirs, FloorLiquidStir), and wades deepest at.
        private const float WadeFrom = 0.02f;
        private const float WadeDeep = 0.4f;

        // A puddle's step is quieter than the footfall under it; wading, it is most of what is heard, lower.
        private const float PuddleVolume = 0.35f;
        private const float WadeVolume = 0.7f;
        private const float WadePitch = 0.8f;

        private const float SplashRange = 12f;

        private static readonly string[] Steps = { Step1, Step2, Step3, Step4 };

        // Splashes still to come: where, when (game time) and how loud.
        private static readonly List<(Vector3 At, float When, float Volume)> Falling = new();

        /// <summary>Client: liquid thrown or spilled from <paramref name="from"/> splashes down where and when its drops land.</summary>
        public static void SplashWhereItLands(Vector3 from, Vector3 velocity, float litres)
        {
            if (!LiquidDrops.Land(from, velocity, out Vector3 landed, out float seconds))
            {
                return;
            }

            FloorLiquidRunner.Ensure();
            Falling.Add((landed, Time.time + seconds, Mathf.Lerp(0.4f, 0.9f, Mathf.Clamp01(litres / 4f))));
        }

        // What a foot landing at the point treads in: nothing on a film or a dry stain.
        internal static FootstepAudio.UnderfootSound StepIn(Vector3 foot)
        {
            float litres = FloorLiquidView.WetUnder(foot, FloorLiquidCatalog.Instance, out float level);
            if (litres < PuddleLitres)
            {
                return default;
            }

            float deep = Mathf.InverseLerp(WadeFrom, WadeDeep, level);
            return new FootstepAudio.UnderfootSound(Steps[Random.Range(0, Steps.Length)], Mathf.Lerp(PuddleVolume, WadeVolume, deep),
                Mathf.Lerp(1f, WadePitch, deep) * Random.Range(0.92f, 1.08f), level >= WadeFrom);
        }

        internal static void Tick()
        {
            for (int i = Falling.Count - 1; i >= 0; i--)
            {
                (Vector3 at, float when, float volume) = Falling[i];
                if (Time.time < when)
                {
                    continue;
                }

                Falling.RemoveAt(i);
                FloorLiquidStir.Dent(at, volume);
                if (SubSystems.TryGet(out AudioSubSystem audio))
                {
                    audio.PlayAudioSourceLocal(AudioType.Sfx, Splash, at, null, false, volume, Random.Range(0.92f, 1.08f), 1f, SplashRange);
                }
            }
        }

        internal static void Clear() => Falling.Clear();
    }
}
