#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// /tg/station tool and assembly sounds, the owner's Sound Bible picks: welder, crowbar, wrench ratchet,
    /// wirecutters, screwdriver, sheet/part placement (<c>deconstruct.ogg</c>), and rustle. Also holds the
    /// optional repeating work-cue hook (sparks + welder hiss, crowbar scrapes) registered by
    /// <c>ConstructionPlacementSubSystem</c> so <see cref="AssemblyStepInteraction"/> plays work cues without
    /// introducing a Systems folder cycle.
    /// </summary>
    public static class AssemblyToolAudio
    {
        /// <summary>/tg/ <c>welder.ogg</c> and <c>welder2.ogg</c>.</summary>
        public static readonly string[] Welder = { "d51c22cac1214820a6ccfe7c58a858c6", "32b7c24d52fa498abf7f8aa5ec1276dd" };

        /// <summary>/tg/ <c>crowbar.ogg</c>.</summary>
        public static readonly string[] Crowbar = { "15667672264f48fa8cfea04fb3a4d665" };

        /// <summary>/tg/ <c>deconstruct.ogg</c>, played as a sheet, tile, pane or frame stage is placed.</summary>
        public const string Placed = "dbac4c0cef5f4c5cbc352f6b6d5aba15";

        /// <summary>/tg/ <c>ratchet.ogg</c>.</summary>
        public const string Wrench = "10541495d24059f8889b16a9de27424a";

        /// <summary>/tg/ <c>wirecutter.ogg</c> (registered via <c>NukeWireCut.ogg</c>).</summary>
        public const string Wirecutters = "c71b390cba490a1af818076d0edd59f2";

        /// <summary>/tg/ <c>screwdriver.ogg</c> and <c>screwdriver2.ogg</c>.</summary>
        public static readonly string[] Screwdriver = { "323cd67371550844bacaffa5894e1b5d", "275d051198dc3b84a9d657b8a9445e38" };

        /// <summary>/tg/ <c>tools/rped.ogg</c>, the rapid part exchange device at work.</summary>
        public const string Rped = "aecddc799d894de8be8317e1d2bfac79";

        private const float Volume = 0.5f;
        private const float MaxRange = 14f;

        /// <summary>Server hook registered by <c>ConstructionPlacementSubSystem</c> for repeating work cues, particles, and consumable hand hiding.</summary>
        public static Func<Vector3, Vector3, AssemblyToolKind, AssemblyWorkVfxKind, NetworkObject, float, int> BeginWorkCue;

        /// <summary>Server hook registered by <c>ConstructionPlacementSubSystem</c> to stop a work cue and restore hidden items.</summary>
        public static Action<int> EndWorkCue;

        /// <summary>Server hook registered by <c>ConstructionPlacementSubSystem</c> for completion smoke and material particles.</summary>
        public static Action<Vector3, Vector3, AssemblyWorkVfxKind> CompleteWorkBurst;

        public static int ServerBeginWorkCue(Vector3 point, Vector3 worker, AssemblyToolKind tool,
            AssemblyWorkVfxKind vfx, NetworkObject hiddenItem, float seconds) =>
            InstanceFinder.IsServerStarted && BeginWorkCue != null
                ? BeginWorkCue(point, worker, tool, vfx, hiddenItem, seconds)
                : 0;

        public static void ServerEndWorkCue(int cueId)
        {
            if (InstanceFinder.IsServerStarted && cueId > 0)
            {
                EndWorkCue?.Invoke(cueId);
            }
        }

        public static void ServerPlayCompleteBurst(Vector3 point, Vector3 worker, AssemblyWorkVfxKind vfx)
        {
            if (InstanceFinder.IsServerStarted && vfx != AssemblyWorkVfxKind.None)
            {
                CompleteWorkBurst?.Invoke(point, worker, vfx);
            }
        }

        /// <summary>Server: a step that spent material sets it in place with /tg/'s clunk.</summary>
        public static void ServerPlayPlaced(Vector3 position) => ServerPlay(Placed, position);

        public static void ServerPlayRped(Vector3 position) => ServerPlay(Rped, position);

        /// <summary>Server: one crowbar pry, as a supply crate's lid comes off.</summary>
        public static void ServerPlayCrowbar(Vector3 position) => ServerPlay(Crowbar[0], position);

        /// <summary>Server: a wrench starting on a bolt.</summary>
        public static void ServerPlayWrench(Vector3 position) => ServerPlay(Wrench, position);

        /// <summary>Server: wirecutters snipping cables (/tg/ <c>wirecutter.ogg</c>).</summary>
        public static void ServerPlayWirecutters(Vector3 position) => ServerPlay(Wirecutters, position);

        /// <summary>Server: a screwdriver turning screws (/tg/ <c>screwdriver.ogg</c>/<c>screwdriver2.ogg</c>).</summary>
        public static void ServerPlayScrewdriver(Vector3 position) =>
            ServerPlay(Screwdriver[Random.Range(0, Screwdriver.Length)], position);

        /// <summary>Server: furniture bolted down or freed, /tg/'s clunk.</summary>
        public static void ServerPlaySecured(Vector3 position) => ServerPlay(Placed, position);

        /// <summary>Server: soft handling rustle (/tg/ <c>rustle1-5.ogg</c>) while fitting parts or wrapping cable.</summary>
        public static void ServerPlayRustle(Vector3 position)
        {
            if (InstanceFinder.IsServerStarted && SubSystems.TryGet(out AudioSubSystem audio))
            {
                string clip = StorageAudio.Rustle[Random.Range(0, StorageAudio.Rustle.Length)];
                audio.PlayAudioSource(AudioType.Sfx, clip, position, null, false, Volume, Random.Range(0.9f, 1.1f), 1f, 10f);
            }
        }

        private static void ServerPlay(string clipId, Vector3 position)
        {
            if (InstanceFinder.IsServerStarted && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, clipId, position, null, false, Volume, Random.Range(0.95f, 1.05f),
                    1f, MaxRange);
            }
        }
    }
}
