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

        /// <summary>They rev up, about to jump.</summary>
        SpoolUp,

        /// <summary>It jumps into hyperspace.</summary>
        Launch,

        /// <summary>It comes out of hyperspace, at the station or at CentCom.</summary>
        Arrival,
    }

    /// <summary>
    /// The shuttle's hyperspace sounds, /tg/'s (made louder), heard from its engines: they rev up as it charges
    /// and jump as it does, as in /tg/. It is heard coming out at CentCom, and at the station too, as in SS14.
    /// </summary>
    public static class EvacEngineAudio
    {
        public const string HyperspaceBegin = "42a0a69d09c2478fb6ffbe6d17f51cab";
        public const string HyperspaceProgress = "e218298c108d4fb38b2305eb7aaadc73";
        public const string HyperspaceEnd = "9671c7ba25a94519971c5def891cc359";

        /// <summary>At full strength the length of the hull, and gone at two and a half times that (/tg/).</summary>
        private const float FullRange = 14f;
        private const float HearingRange = 35f;

        private const float Volume = 1f;

        /// <summary>What every shuttle engine's and compressor's asset name starts with.</summary>
        private const string EnginePrefix = "ShuttleEngine";

        /// <summary>What is heard when they go from <paramref name="before"/> to <paramref name="now"/>.</summary>
        public static EvacEngineCue Due(ShuttleDriveState before, ShuttleDriveState now) => now switch
        {
            _ when before == now => EvacEngineCue.None,
            ShuttleDriveState.Charging => EvacEngineCue.SpoolUp,
            ShuttleDriveState.Hyperspace => EvacEngineCue.Launch,
            _ => before == ShuttleDriveState.Hyperspace ? EvacEngineCue.Arrival : EvacEngineCue.None,
        };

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

        /// <summary>
        /// Which way the shuttle's nose points on its own map: from its engines through its middle, along the hull. North when it
        /// has no engines.
        /// </summary>
        public static Direction NoseOf(TileGroup shuttle)
        {
            Vector3 engines = EnginesOf(shuttle);
            Vector2 ahead = ((Vector2)(shuttle.size - Vector2Int.one) / 2f) - new Vector2(engines.x, engines.z);
            if (Mathf.Abs(ahead.x) > Mathf.Abs(ahead.y))
                return ahead.x > 0f ? Direction.East : Direction.West;
            return ahead.y >= 0f ? Direction.North : Direction.South;
        }

        /// <summary>
        /// Plays <paramref name="cue"/> on this client from the engines, at <paramref name="engines"/> on the grid, and flies along
        /// with it. A jump is also heard where it was made: <paramref name="jumpedFrom"/>, by those it leaves behind.
        /// </summary>
        internal static void Play(EvacEngineCue cue, ShuttleGrid grid, Vector3 engines, Vector3 jumpedFrom)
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

            if (cue == EvacEngineCue.Launch)
                audio.PlayAudioSourceLocal(AudioType.Sfx, clip, jumpedFrom, null, volume: Volume, minRange: FullRange, maxRange: HearingRange);

            AudioSource source = audio.PlayAudioSourceLocal(AudioType.Sfx, clip, grid.Shown.PointToWorld(engines), grid.NetworkObject,
                volume: Volume, minRange: FullRange, maxRange: HearingRange);

            // The hull carries it: a bulkhead between the cabin and the engines is no muffle.
            if (source != null && source.TryGetComponent(out AudioSourceOcclusion occlusion))
                occlusion.HearThroughWalls();
        }
    }
}
