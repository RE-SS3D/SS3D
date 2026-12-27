using System;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Evacuation
{
    /// <summary>What the shuttle's engines are heard doing.</summary>
    public enum EvacEngineCue : byte
    {
        None,

        /// <summary>They rev up, about to leave.</summary>
        SpoolUp,

        /// <summary>It jumps into hyperspace.</summary>
        Launch,

        /// <summary>It comes out of hyperspace, at the station or at CentCom.</summary>
        Arrival,
    }

    /// <summary>
    /// The shuttle's hyperspace sounds, /tg/'s (made louder), heard from its engines. They rev up <see cref="SpoolUpLead"/> before it leaves
    /// and jump as it does, as in /tg/. It is heard coming out at CentCom, and at the station too, as in SS14.
    /// </summary>
    public static class EvacEngineAudio
    {
        public const string HyperspaceBegin = "42a0a69d09c2478fb6ffbe6d17f51cab";
        public const string HyperspaceProgress = "e218298c108d4fb38b2305eb7aaadc73";
        public const string HyperspaceEnd = "9671c7ba25a94519971c5def891cc359";

        /// <summary>Seconds before departure, as /tg/ has it.</summary>
        public const float SpoolUpLead = 5f;

        /// <summary>The arrival clip's length: it is over as the shuttle gets there, before the round's end talks over it.</summary>
        public const float ArrivalLead = 6f;

        /// <summary>At full strength the length of the hull, and gone at two and a half times that (/tg/).</summary>
        private const float FullRange = 14f;
        private const float HearingRange = 35f;

        private const float Volume = 1f;

        /// <summary>What every shuttle engine's and compressor's asset name starts with.</summary>
        private const string EnginePrefix = "ShuttleEngine";

        /// <summary>
        /// What is heard when the clock goes from <paramref name="secondsBefore"/> left of <paramref name="before"/> to
        /// <paramref name="secondsNow"/> left of <paramref name="now"/>.
        /// </summary>
        public static EvacEngineCue Due(EvacPhase before, float secondsBefore, EvacPhase now, float secondsNow)
        {
            if (before != now)
                return now == EvacPhase.InTransit ? EvacEngineCue.Launch : EvacEngineCue.None;

            return now switch
            {
                EvacPhase.Docked when Passes(SpoolUpLead) => EvacEngineCue.SpoolUp,
                EvacPhase.Called or EvacPhase.InTransit when Passes(ArrivalLead) => EvacEngineCue.Arrival,
                _ => EvacEngineCue.None,
            };

            bool Passes(float lead) => secondsBefore > lead && secondsNow <= lead;
        }

        /// <summary>The middle of the shuttle's engines, on its own map; the middle of the hull when it has none.</summary>
        public static Vector3 EnginesOf(TileGroup shuttle)
        {
            Vector2 sum = Vector2.zero;
            int engines = 0;
            foreach (SavedPlacedTileObject tile in shuttle.tiles)
            {
                if (!tile.tileObjectSOName.StartsWith(EnginePrefix, StringComparison.Ordinal))
                    continue;

                sum += tile.origin;
                engines++;
            }

            Vector2 middle = engines > 0 ? sum / engines : (Vector2)(shuttle.size - Vector2Int.one) / 2f;
            return new Vector3(middle.x, 1f, middle.y);
        }

        /// <summary>Plays <paramref name="cue"/> on this client, at <paramref name="engines"/> on the grid, and flies along with it.</summary>
        internal static void Play(EvacEngineCue cue, ShuttleGrid grid, Vector3 engines)
        {
            string clip = cue switch
            {
                EvacEngineCue.SpoolUp => HyperspaceBegin,
                EvacEngineCue.Launch => HyperspaceProgress,
                EvacEngineCue.Arrival => HyperspaceEnd,
                _ => null,
            };
            if (clip == null || grid == null || !SubSystems.TryGet(out AudioSubSystem audio))
                return;

            AudioSource source = audio.PlayAudioSourceLocal(AudioType.Sfx, clip, grid.Shown.PointToWorld(engines), grid.NetworkObject,
                volume: Volume, minRange: FullRange, maxRange: HearingRange);

            // The hull carries it: a bulkhead between the cabin and the engines is no muffle.
            if (source != null && source.TryGetComponent(out AudioSourceOcclusion occlusion))
                occlusion.HearThroughWalls();
        }
    }
}
