using FishNet;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity.Events;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// /tg/'s <c>do_sparks</c>: a crackle, and heat that can set plasma alight (<see cref="ServerSparked"/>, which
    /// atmospherics listens to). Pass the sparking component as sender so a wall mount's heat reaches the room it faces.
    /// Callers draw their own spark particles.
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

            new ServerSparked(AirPosition(sender as Component, position), Temperature).Invoke(sender);
        }

        /// <summary>
        /// Where a spark's heat lands: a wall mount (light fixture, APC) stands on its wall's tile, which holds no air,
        /// so its sparks land on the tile it faces, as <c>AreaDeviceTileResolver.GetTileInFront</c> does for areas.
        /// </summary>
        public static Vector3 AirPosition(Component source, Vector3 position)
        {
            PlacedTileObject placed = source != null ? source.GetComponentInParent<PlacedTileObject>() : null;
            bool wallMounted = placed != null && placed.Layer is TileLayer.WallMountHigh or TileLayer.WallMountLow;
            return wallMounted ? AirPosition(position, placed.WorldOrigin, placed.Direction) : position;
        }

        /// <summary>The middle of the tile in front of a wall mount at <paramref name="origin"/> facing <paramref name="facing"/>.</summary>
        public static Vector3 AirPosition(Vector3 position, Vector2Int origin, Direction facing)
        {
            Vector2Int front = origin + TileHelper.CoordinateDifferenceInFrontFacingDirection(facing);
            return new Vector3(front.x, position.y, front.y);
        }
    }
}
