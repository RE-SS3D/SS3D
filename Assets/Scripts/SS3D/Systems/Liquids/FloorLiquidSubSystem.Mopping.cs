using System;
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Liquids;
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
            if (!TryWipe(point, out TileCoord tile, out float floorY, out _, out _))
            {
                return false;
            }

            // Along the tile, so the film fills it and stays off its neighbours.
            Vector3 middle = new(tile.Grid.x, point.y, tile.Grid.y);
            ServerMark(middle, Mathf.Round(yaw / 90f) * 90f, FloorMarkShape.Film, FilmMetres, FilmStrength,
                FloorLiquidKinds.Current.MixOf(wetWith));
            ObserversMopped(tile.Grid, floorY);
            return true;
        }

        /// <summary>Client: liquid lies on the floor tile under <paramref name="point"/>: a pool, prints, drips or a wet film.</summary>
        public bool HasFloorLiquidAt(Vector3 point)
        {
            FloorMarkView.GetAt(point, out FloorMark mark, out FloorMark film);
            return FloorLiquidView.TryGetAt(point, out _, out _) || mark.Strength > 0 || film.Strength > 0;
        }

        /// <summary>
        /// Server: the map editor's Delete. Wipes the floor tile under <paramref name="point"/> as a mop does, leaving it dry, and
        /// gives what lay in its pool. False if there was nothing on it.
        /// </summary>
        public bool ServerWipeFloor(Vector3 point, out MapEditorLiquidBall pool)
        {
            pool = default;
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (kinds == null || !TryWipe(point, out TileCoord tile, out float floorY, out FloorLiquidMix mix, out bool wasWet))
            {
                return false;
            }

            List<MapEditorLiquidPortion> portions = new();
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                ReagentDefinition reagent = kinds.Reagent(mix.Kinds[slot]);
                if (reagent != null && mix.Litres[slot] > 0f)
                {
                    portions.Add(new MapEditorLiquidPortion { LiquidId = reagent.Id, Litres = mix.Litres[slot] });
                }
            }

            pool = new MapEditorLiquidBall { Position = new Vector3(tile.Grid.x, floorY, tile.Grid.y), Liquids = portions.ToArray() };
            ObserversMopped(tile.Grid, floorY);
            SyncTilesNow();
            return wasWet;
        }

        public void ServerRestoreFloor(in MapEditorLiquidBall pool)
        {
            if (pool.Liquids == null)
            {
                return;
            }

            foreach (MapEditorLiquidPortion portion in pool.Liquids)
            {
                ServerPour(pool.Position, portion.LiquidId, portion.Litres);
            }

            SyncTilesNow();
        }

        // Takes the pool and the marks off the floor tile under a point: what lay in the pool, and whether anything was there.
        // False where there is no floor.
        private bool TryWipe(Vector3 point, out TileCoord tile, out float floorY, out FloorLiquidMix mix, out bool wasWet)
        {
            tile = default;
            floorY = 0f;
            mix = default;
            wasWet = false;
            if (!IsServerInitialized || !TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem))
            {
                return false;
            }

            tile = tileSystem.QueryService.WorldToTile(point);
            if (!tiles.HasFloor(tile) || !FloorLiquidGround.TryFloorUnder(point, out floorY))
            {
                return false;
            }

            mix = tiles.MixAt(tile);
            wasWet = tiles.Take(tile);
            wasWet |= _marks != null && _marks.Wipe(tile.Grid);
            return true;
        }

        // Sends what changed on the tiles now, not at the next step: the editor's pause holds the steps.
        private void SyncTilesNow()
        {
            if (TryGetTiles(out FloorLiquidTiles tiles, out _) && tiles.TakeChanges(_changes))
            {
                ObserversSync(_changes.ToArray());
            }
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
