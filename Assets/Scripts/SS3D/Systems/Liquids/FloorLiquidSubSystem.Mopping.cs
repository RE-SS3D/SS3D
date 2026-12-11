using System;
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Mopping a floor tile (cleaning.md §3): the liquid and every mark on it go, and a thin film of what the mop was wet with
    /// lies over the whole tile in their place. A film of water slips a runner and is gone once it dries; a mop that was
    /// dipped in blood leaves blood.
    /// </summary>
    public sealed partial class FloorLiquidSubSystem
    {
        // A little wider than the tile, so the ragged edges of mopped tiles side by side join up.
        private const float FilmMetres = 1.1f;

        // How much of a film there is to see, against a drip.
        private const float FilmStrength = 0.45f;

        // Dried this far, a film has nothing left to slip on.
        private const float FilmDry = 0.75f;

        /// <summary>
        /// Client: a floor tile was mopped, its floor at a height; what a machine drew there on its own (a gib's splats) goes
        /// with the rest.
        /// </summary>
        public static event Action<Vector2Int, float> Mopped;

        /// <summary>
        /// Server: mops the floor tile under <paramref name="point"/>, stroked along <paramref name="yaw"/>, with a mop wet with
        /// <paramref name="wetWith"/>. False where there is no floor.
        /// </summary>
        public bool ServerMop(Vector3 point, float yaw, IReadOnlyList<MixtureEntry> wetWith)
        {
            if (!IsServerInitialized || !TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem))
            {
                return false;
            }

            TileCoord tile = tileSystem.QueryService.WorldToTile(point);
            if (!tiles.HasFloor(tile) || !FloorLiquidGround.TryFloorUnder(point, out float floorY))
            {
                return false;
            }

            tiles.Take(tile);
            _marks?.Wipe(tile.Grid);

            // Along the tile, so the film fills it and stays off its neighbours.
            Vector3 middle = new(tile.Grid.x, point.y, tile.Grid.y);
            ServerMark(middle, Mathf.Round(yaw / 90f) * 90f, FloorMarkShape.Film, FilmMetres, FilmStrength,
                FloorLiquidKinds.Current.MixOf(wetWith));
            ObserversMopped(tile.Grid, floorY);
            return true;
        }

        /// <summary>Server: the wet film on the mopped tile under <paramref name="point"/>. False on one that has dried, or wasn't mopped.</summary>
        public bool ServerTryFilm(Vector3 point, out FloorLiquidMix mix)
        {
            mix = default;
            return IsServerInitialized && _marks != null
                   && _marks.TryGetFilm(FloorLiquidView.TileUnder(point), Time.time, out mix, out float dryness) && dryness < FilmDry;
        }

        [ObserversRpc]
        private void ObserversMopped(Vector2Int tile, float floorY)
        {
            FloorLiquidView.Wipe(tile);
            Mopped?.Invoke(tile, floorY);
        }
    }
}
