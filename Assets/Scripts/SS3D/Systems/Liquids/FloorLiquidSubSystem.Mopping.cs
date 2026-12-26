using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Liquids;
using UnityEngine;
#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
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
        internal const float FilmMetres = 1.1f;

        // How much of a film there is to see, against a drip.
        internal const float FilmStrength = 0.45f;

        // Dried this far, a film has nothing left to slip on.
        private const float FilmDry = 0.75f;

        /// <summary>
        /// Client: a floor tile was mopped, or the wall or doorway beside one, its floor at a height; what a machine drew there on its own (a gib's splats) goes
        /// with the rest.
        /// </summary>
        public static event Action<Vector2Int, float> Mopped;

        /// <summary>
        /// Server: mops the floor tile under <paramref name="point"/>, stroked along <paramref name="yaw"/>: its liquid soaks
        /// away to the structure, and <paramref name="filmMl"/> of the mop's mix lies as a film. The walls and doorways beside it
        /// come clean too (<see cref="MopEdges"/>). False where there is no floor.
        /// </summary>
        public bool ServerMop(Vector3 point, float yaw, SubstanceContainer mop, float filmMl)
        {
            if (!TryWipe(point, MatterAccount.Structure, out TileCoord tile, out float floorY, out _, out _, FloorLiquidKinds.MainOf(mop)))
            {
                return false;
            }

            // Along the tile, so the film fills it and stays off its neighbours.
            Moves.Film(new Vector3(tile.Grid.x, point.y, tile.Grid.y), Mathf.Round(yaw / 90f) * 90f, mop, filmMl, FilmMetres, FilmStrength);
            List<TileCoord> clean = MopEdges.Around(tile); // Sent even when the server has nothing on them: a client drew its gib's splats itself.
            foreach (TileCoord edge in clean)
            {
                TryWipe(new Vector3(edge.Grid.x, floorY, edge.Grid.y), MatterAccount.Structure, out _, out _, out _, out _);
            }

            ObserversMopped(clean.Append(tile).ToArray(), floorY);
            return true;
        }

        /// <summary>
        /// Server: as a dry mop, walls and doorways beside it included, but where <paramref name="staysWet"/> names a kind of
        /// liquid (0 for none), a tile's pool or film of it stays and only its marks go. False where there is no floor.
        /// </summary>
        internal bool ServerScrub(Vector3 point, Func<TileCoord, int> staysWet)
        {
            TileCoord tile = FloorLiquidView.TileUnder(point);
            FloorLiquidTiles tiles = ServerTiles;
            if (tiles == null || !tiles.HasFloor(tile) || !FloorLiquidGround.TryFloorUnder(point, out float floorY))
            {
                return false;
            }

            ILookup<bool, TileCoord> byWet = MopEdges.Around(tile).Append(tile).ToLookup(at => staysWet(at) != 0);
            foreach (TileCoord wet in byWet[true])
            {
                _marks?.Wipe(wet.Grid, staysWet(wet));
            }

            foreach (TileCoord dry in byWet[false])
            {
                TryWipe(new Vector3(dry.Grid.x, floorY, dry.Grid.y), MatterAccount.Structure, out _, out _, out _, out _);
            }

            ObserversMopped(byWet[false].ToArray(), floorY);
            ObserversWipedMarks(byWet[true].ToArray(), floorY);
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
            if (FloorLiquidKinds.Current == null
                || !TryWipe(point, MatterAccount.Admin, out TileCoord tile, out float floorY, out FloorLiquidMix mix, out bool wasWet))
            {
                return false;
            }

            pool = FloatingLiquids.ToMap(new Vector3(tile.Grid.x, floorY, tile.Grid.y), mix, default);
            ObserversMopped(new[] { tile }, floorY);
            SyncTilesNow();
            return wasWet;
        }

        /// <summary>
        /// Server: the map editor's Delete with an amount. Takes up to <paramref name="litres"/> off the floor tile under
        /// <paramref name="point"/>, in the shares it's mixed; litres enough for all that is wet there wipe it as
        /// <see cref="ServerWipeFloor"/> does, marks and all. <paramref name="taken"/> is what went, for
        /// <see cref="ServerRestoreFloor"/>. False if nothing did.
        /// </summary>
        public bool ServerTakeFromFloor(Vector3 point, float litres, out MapEditorLiquidBall taken)
        {
            taken = default;
            if (litres >= WetLitresAt(point) - FloorLiquidTiles.DryLitres)
            {
                return ServerWipeFloor(point, out taken);
            }

            if (!FloorLiquidGround.TryFloorUnder(point, out float floorY))
            {
                return false;
            }

            FloorLiquidMix mix = Moves.Scoop(point, MatterSite.External(MatterAccount.Admin), litres);
            Vector2Int tile = FloorLiquidView.TileUnder(point).Grid;
            taken = FloatingLiquids.ToMap(new Vector3(tile.x, floorY, tile.y), mix, default);
            SyncTilesNow();
            return mix.Total > 0f;
        }

        public void ServerRestoreFloor(in MapEditorLiquidBall pool)
        {
            FloatingLiquids.PourFromMap(pool, Moves);
            SyncTilesNow();
        }

        // Takes the pool (to an account, through the ledger) and the marks off the floor tile under a point: what lay in the
        // pool, and whether anything was there. False where there is no floor.
        private bool TryWipe(Vector3 point, MatterAccount to, out TileCoord tile, out float floorY, out FloorLiquidMix mix, out bool wasWet, int wetWith = 0)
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

            wasWet = tiles.LitresAt(tile) > 0f;
            mix = Moves.TakeAll(point, to);
            wasWet |= _marks != null && _marks.Wipe(tile.Grid, wetWith);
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
                   && _marks.TryGetFilm(FloorLiquidView.TileUnder(point).Grid, Time.time, out mix, out float dryness) && dryness < FilmDry;
        }

        // The pools stay on screen, what a machine drew on the tiles on its own goes.
        [ObserversRpc]
        private void ObserversWipedMarks(TileCoord[] tiles, float floorY)
        {
            foreach (TileCoord tile in tiles)
            {
                Mopped?.Invoke(tile.Grid, floorY);
            }
        }

        [ObserversRpc]
        private void ObserversMopped(TileCoord[] tiles, float floorY)
        {
            foreach (TileCoord tile in tiles)
            {
                FloorLiquidView.Wipe(tile);
                Mopped?.Invoke(tile.Grid, floorY);
            }
        }
    }
}
