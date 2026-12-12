using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The live station as an arc sees it (server). Targets come from a physics box around the jump point:
    /// coils, grounding rods, living bodies, machines (anything wired to power) and objects (items and furniture). An arc sees a
    /// tile it could see along the tile grid: walls and shut doors stop it, windows don't, as /tg/'s <c>oview</c>.
    /// </summary>
    public sealed class SupermatterArcWorld : ISupermatterArcWorld
    {
        /// <summary>/tg/ <c>/obj/zap_act</c>: anything but a coil or a rod passes on half.</summary>
        public const float ObjectPassShare = 0.5f;

        /// <summary>Where a bolt meets a grounding rod: the ball on top of its pole (m).</summary>
        public const float GroundingRodTop = 1.5f;

        /// <summary>/tg/ <c>/obj/machinery/zap_act</c> with <c>ZAP_OBJ_DAMAGE</c>: <c>take_damage(power × 2.5e-4)</c>.</summary>
        public const float MachineDamagePerJoule = 2.5e-4f;

        /// <summary>How far above and below the jump point targets are looked for (m).</summary>
        private const float HalfHeight = 2f;

        private Collider[] _overlap = new Collider[256];
        private readonly HashSet<Component> _seen = new();

        private AtmosSimulation _turf;
        private ITileQueryService _tiles;
        private int _mapId;
        private NetworkObject _source;

        /// <summary>Points the world at this step's atmos grid and map.</summary>
        public void Begin(AtmosSimulation turf, int mapId, NetworkObject source)
        {
            _turf = turf;
            _mapId = mapId;
            _source = source;
            _tiles = SubSystems.TryGet(out TileSubSystem tileSystem) ? tileSystem.QueryService : null;
        }

        public void Gather(in SupermatterArcTarget from, int range, List<SupermatterArcTarget> into)
        {
            Vector3 half = new(range + 0.5f, HalfHeight, range + 0.5f);
            int count = Physics.OverlapBoxNonAlloc(from.Point, half, _overlap, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
            // A built room's floors, walls and pipes alone can fill the buffer and cut the real targets: grow it and ask again.
            while (count == _overlap.Length)
            {
                _overlap = new Collider[_overlap.Length * 2];
                count = Physics.OverlapBoxNonAlloc(from.Point, half, _overlap, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
            }

            _seen.Clear();
            for (int i = 0; i < count; i++)
            {
                if (!TryClassify(_overlap[i], out SupermatterArcTargetKind kind, out Component handle))
                    continue;

                if (ReferenceEquals(handle, from.Handle) || !_seen.Add(handle))
                    continue;

                Vector3 point = handle.transform.position + Vector3.up * PointHeight(kind);
                Vector2Int tile = TileCoord.At(point, _mapId).Grid;
                if (Chebyshev(tile, from.Tile) > range || !InSight(from.Tile, tile))
                    continue;

                into.Add(new SupermatterArcTarget(kind, handle, tile, point));
            }
        }

        public float PressureKpa(Vector2Int tile) => _turf != null ? _turf.GetCellPressure(new TileCoord(_mapId, tile.x, tile.y)) : 0f;

        public float ZapAct(in SupermatterArcTarget target, float joules, bool objectDamage)
        {
            if (target.Handle is TeslaCoil coil && coil != null && coil.Anchored)
                return coil.ServerTakeArc(joules);

            if (target.Handle is GroundingRod rod && rod != null && rod.Anchored)
                return rod.ServerTakeArc(joules);

            if (objectDamage && target.Handle is Component component && component != null
                && component.TryGetComponent(out BreakableDevice device))
            {
                device.ServerApplyDamage(joules * MachineDamagePerJoule, StructuralDamageSource.Other, target.Point, Vector3.up,
                    StructuralDamageKind.Heat);
            }

            return joules * ObjectPassShare;
        }

        public void Shock(in SupermatterArcTarget target, float damage)
        {
            if (target.Handle is Entity entity && entity != null)
                Electrocution.ServerArcShock(entity, damage, _source);
        }

        /// <summary>
        /// Walks the tiles between two tiles (Bresenham, ends excluded); a wall or a shut door on any of them hides
        /// the far one. Without a tile map, or on the same tile, everything is in sight.
        /// </summary>
        public bool InSight(Vector2Int from, Vector2Int to)
        {
            // The walk steps before it compares, so a target on the source's own tile would never be reached.
            if (_tiles == null || from == to)
                return true;

            int dx = Mathf.Abs(to.x - from.x);
            int dy = -Mathf.Abs(to.y - from.y);
            int sx = from.x < to.x ? 1 : -1;
            int sy = from.y < to.y ? 1 : -1;
            int error = dx + dy;
            int x = from.x;
            int y = from.y;
            while (true)
            {
                int doubled = 2 * error;
                if (doubled >= dy)
                {
                    error += dy;
                    x += sx;
                }

                if (doubled <= dx)
                {
                    error += dx;
                    y += sy;
                }

                if (x == to.x && y == to.y)
                    return true;

                if (_tiles.TryGetOccupancy(new TileCoord(_mapId, x, y), out TileOccupancy occupancy) && occupancy.BlocksVision)
                    return false;
            }
        }

        public static int Chebyshev(Vector2Int a, Vector2Int b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));

        /// <summary>Sorts a collider into the ladder. Floors, walls, cables and pipes aren't targets; nor is a crystal.</summary>
        private static bool TryClassify(Collider collider, out SupermatterArcTargetKind kind, out Component handle)
        {
            kind = SupermatterArcTargetKind.Object;
            handle = null;
            if (collider == null || collider.GetComponentInParent<SupermatterCrystal>() != null)
                return false;

            TeslaCoil coil = collider.GetComponentInParent<TeslaCoil>();
            if (coil != null)
            {
                kind = coil.Anchored ? SupermatterArcTargetKind.Coil : SupermatterArcTargetKind.Machine;
                handle = coil;
                return true;
            }

            GroundingRod rod = collider.GetComponentInParent<GroundingRod>();
            if (rod != null)
            {
                kind = rod.Anchored ? SupermatterArcTargetKind.Rod : SupermatterArcTargetKind.Machine;
                handle = rod;
                return true;
            }

            Entity entity = collider.GetComponentInParent<Entity>();
            if (entity != null)
            {
                HumanHealthController health = entity.GetComponentInChildren<HumanHealthController>();
                if (health == null || health.Snapshot.State == HealthState.Dead)
                    return false;

                kind = SupermatterArcTargetKind.Living;
                handle = entity;
                return true;
            }

            Item item = collider.GetComponentInParent<Item>();
            if (item != null)
            {
                handle = item;
                return true;
            }

            PlacedTileObject placed = collider.GetComponentInParent<PlacedTileObject>();
            if (placed == null || !IsStanding(placed.Layer))
                return false;

            handle = placed;
            kind = placed.TryGetComponent(out Electricity.IElectricDevice _) ? SupermatterArcTargetKind.Machine : SupermatterArcTargetKind.Object;
            return true;
        }

        /// <summary>Furniture and wall mounts stand in the room; turfs, cables and pipes don't.</summary>
        private static bool IsStanding(TileLayer layer) =>
            layer is TileLayer.FurnitureBase or TileLayer.FurnitureTop or TileLayer.WallMountHigh or TileLayer.WallMountLow;

        private static float PointHeight(SupermatterArcTargetKind kind) => kind switch
        {
            SupermatterArcTargetKind.Living => 1.1f,
            SupermatterArcTargetKind.Coil => 1.2f,
            SupermatterArcTargetKind.Rod => GroundingRodTop,
            SupermatterArcTargetKind.Object => 0.3f,
            _ => 0.8f,
        };
    }
}
