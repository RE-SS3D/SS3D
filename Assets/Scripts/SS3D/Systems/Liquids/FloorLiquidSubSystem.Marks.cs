using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Footprints and drips on the floor (<see cref="FloorMarks"/>), and what a foot lands in. Marks are sent in the frame
    /// they are left, not on the liquid's step: a print shows as the foot lifts off it.
    /// </summary>
    public sealed partial class FloorLiquidSubSystem
    {
        // Drips on one tile before more of them run together into a pool.
        private const int MostDripsOnTile = 5;

        // Liquid this far above or below a foot isn't under it.
        private const float FootHeight = 0.3f;

        private readonly List<FloorMark> _markChanges = new();

        private FloorMarks _marks;

        /// <summary>Server: the footprints and drips there are.</summary>
        internal int ServerMarkCount => _marks?.Count ?? 0;

        /// <summary>
        /// Server: the liquid a foot at <paramref name="point"/> lands in, as far as its pool is drawn to reach, and how far it
        /// has dried. False on a dry floor; footprints and drips don't count.
        /// </summary>
        public bool ServerTryUnderfoot(Vector3 point, out FloorLiquidMix mix, out float dryness)
        {
            mix = default;
            dryness = 0f;
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (!IsServerInitialized || _tiles == null || _tiles.Count == 0 || catalog == null
                || !SubSystems.TryGet(out TileSubSystem tileSystem) || tileSystem.QueryService == null)
            {
                return false;
            }

            TileCoord tile = tileSystem.QueryService.WorldToTile(point);
            float most = 0f;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    TileCoord from = new(tile.MapId, tile.Grid + new Vector2Int(dx, dz));
                    if (!_tiles.TryGetPool(from, out FloorLiquidPool pool) || pool.Litres <= most
                        || !FloorLiquidMound.Reaches(pool.Open, -dx, -dz) || Mathf.Abs(pool.FloorY - point.y) > FootHeight)
                    {
                        continue;
                    }

                    Vector2 centre = from.Grid + FloorLiquidMound.Centre(catalog, pool.Entry, pool.Litres, pool.Thickness, 0f);
                    float reach = FloorLiquidMound.Reach(catalog, pool.Litres, pool.Thickness);
                    if ((new Vector2(point.x, point.z) - centre).sqrMagnitude <= reach * reach)
                    {
                        most = pool.Litres;
                        mix = pool.Mix;
                        dryness = pool.Dryness;
                    }
                }
            }

            return most > 0f;
        }

        /// <summary>
        /// Server: leaves a mark of <paramref name="mix"/> on the floor under <paramref name="point"/>, pointing along
        /// <paramref name="yaw"/>, <paramref name="metres"/> long and as strong (0 to 1) as <paramref name="strength"/>.
        /// False where there is no floor.
        /// </summary>
        public bool ServerMark(Vector3 point, float yaw, FloorMarkShape shape, float metres, float strength, in FloorLiquidMix mix)
        {
            if (!IsServerInitialized || mix.Main == 0 || !TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem)
                || !tiles.HasFloor(tileSystem.QueryService.WorldToTile(point)) || !FloorLiquidGround.TryFloorUnder(point, out float floorY))
            {
                return false;
            }

            _marks ??= new FloorMarks(FloorLiquidKinds.Current.Traits);
            _marks.Add(FloorMark.At(new Vector3(point.x, floorY, point.z), yaw, shape, metres, strength, mix), Time.time);
            return true;
        }

        /// <summary>
        /// Server: a drop of a reagent lands under <paramref name="point"/>. It marks a dry floor; on a pool, or where
        /// <see cref="MostDripsOnTile"/> lie already, it pours, so blood dripping on one spot becomes a pool.
        /// </summary>
        public bool ServerDrip(Vector3 point, string reagentId, float litres) => ServerDrip(point, reagentId, litres, null);

        /// <summary>
        /// Server: <see cref="ServerDrip(Vector3, string, float)"/> with <paramref name="carried"/> mixed into the drop (by
        /// registry index, in mL): the reagents a bleeding body's blood carries (2026-12_matter-model.md phase 3).
        /// </summary>
        public bool ServerDrip(Vector3 point, string reagentId, float litres, IReadOnlyList<MixtureEntry> carried)
        {
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (!IsServerInitialized || litres <= 0f || kinds == null || !kinds.TryGetKind(reagentId, out byte kind))
            {
                return false;
            }

            FloorLiquidMix mix = new(kind, litres);
            if (carried != null)
            {
                mix.Add(kinds.MixOf(carried));
                litres = mix.Total;
            }

            bool isPool = ServerLitresAt(point) > 0f || (_marks != null && _marks.DripsOn(FloorLiquidView.TileUnder(point)) >= MostDripsOnTile);
            if (isPool)
            {
                // Less than this doesn't wet a tile.
                return ServerPour(point, mix.Share(Mathf.Max(litres, FloorLiquidTiles.DryLitres)));
            }

            // As wide as its litres cover, drops flung past the rim included.
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            float across = FloorLiquidMound.Reach(catalog, mix.Total, kinds.TraitsOf(kind).Thickness) * 2f * catalog.DripSpread;
            return ServerMark(point, Random.Range(0f, 360f), FloorMarkShape.Drip, across, 1f, mix);
        }

        private void RecheckMarks()
        {
            if (_marks != null && _marks.Count > 0 && SubSystems.TryGet(out TileSubSystem tileSystem) && tileSystem.CurrentMap != null)
            {
                int mapId = tileSystem.CurrentMap.MapId;
                _marks.Recheck(Time.time, tile => _tiles.HasFloor(new TileCoord(mapId, tile)));
            }
        }

        private void SendMarks()
        {
            if (IsServerInitialized && _marks != null && _marks.TakeChanges(_markChanges, Time.time))
            {
                ObserversSyncMarks(_markChanges.ToArray());
            }
        }

        private void ClearMarks()
        {
            _marks?.Clear();
            ObserversClearMarks();
        }

        [ObserversRpc]
        private void ObserversSyncMarks(FloorMark[] marks) => FloorMarkView.Sync(marks);

        [ObserversRpc]
        private void ObserversClearMarks() => FloorMarkView.Clear();

        [TargetRpc]
        private void TargetSyncMarks(NetworkConnection connection, FloorMark[] marks)
        {
            FloorMarkView.Clear();
            FloorMarkView.Sync(marks);
        }
    }
}
