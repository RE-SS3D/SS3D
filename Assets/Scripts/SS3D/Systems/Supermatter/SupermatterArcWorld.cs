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
using SS3D.Systems.Tile.Connections;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The live station as an arc sees it (server). Targets come from a physics box around the jump point:
    /// coils, grounding rods, living bodies, machines (anything wired to power) and objects (items and furniture). An arc sees a
    /// tile it could see along the tile grid: walls and shut doors stop it, windows don't, as /tg/'s <c>oview</c>.
    /// A step's arcs jump many times through the same room, so a target's collider is sorted once per step
    /// (<see cref="Begin"/>), and the floors, walls and pipes that are no target are remembered for
    /// <see cref="ForgetIgnoredSteps"/> steps. The query skips the layers that never hold a target, and a tile's
    /// sight block is read once per step.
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

        /// <summary>Steps a collider found to be no target is skipped unsorted (10 s of arcs at two steps a second).</summary>
        internal const int ForgetIgnoredSteps = 20;

        private Collider[] _overlap = new Collider[256];
        private readonly HashSet<Component> _seen = new();
        private readonly Dictionary<Collider, Sorted> _sorted = new();
        private readonly HashSet<Collider> _ignored = new();
        private readonly Dictionary<Vector2Int, bool> _blocksSight = new();
        private int _stepsSinceForget;
        private int _queryMask;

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
            _sorted.Clear();
            _blocksSight.Clear();
            Sorts = 0;
            if (++_stepsSinceForget > ForgetIgnoredSteps)
            {
                // Destroyed colliders drop out, and anything that became a target is seen again.
                _ignored.Clear();
                _stepsSinceForget = 1;
            }

            if (_queryMask == 0)
            {
                // Ceiling blocks and vision occluders are about 40% of a built room's colliders and never a target.
                _queryMask = ~LayerMask.GetMask(StationBounds.CeilingLayerName, VisionOccluder.LayerName, "UI", "TransparentFX");
            }
        }

        /// <summary>Colliders sorted into the ladder since <see cref="Begin"/>; a repeat look at one is free.</summary>
        internal int Sorts { get; private set; }

        public void Gather(in SupermatterArcTarget from, int range, List<SupermatterArcTarget> into)
        {
            Vector3 half = new(range + 0.5f, HalfHeight, range + 0.5f);
            int mask = _queryMask != 0 ? _queryMask : ~0;
            int count = Physics.OverlapBoxNonAlloc(from.Point, half, _overlap, Quaternion.identity, mask, QueryTriggerInteraction.Collide);
            // A built room's floors, walls and pipes alone can fill the buffer and cut the real targets: grow it and ask again.
            while (count == _overlap.Length)
            {
                _overlap = new Collider[_overlap.Length * 2];
                count = Physics.OverlapBoxNonAlloc(from.Point, half, _overlap, Quaternion.identity, mask, QueryTriggerInteraction.Collide);
            }

            _seen.Clear();
            for (int i = 0; i < count; i++)
            {
                Collider collider = _overlap[i];
                if (collider == null)
                    continue;

                if (_ignored.Contains(collider))
                    continue;

                if (!_sorted.TryGetValue(collider, out Sorted sorted))
                {
                    sorted = Sort(collider);
                    Sorts++;
                    if (sorted.Handle == null)
                    {
                        _ignored.Add(collider);
                        continue;
                    }

                    _sorted[collider] = sorted;
                }

                Component handle = sorted.Handle;
                SupermatterArcTargetKind kind = sorted.Kind;
                // A body can die to an earlier bolt of the same step; a struck machine can break away.
                if (handle == null || (sorted.Health != null && sorted.Health.Snapshot.State == HealthState.Dead))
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

                if (BlocksSight(new Vector2Int(x, y)))
                    return false;
            }
        }

        private bool BlocksSight(Vector2Int tile)
        {
            if (!_blocksSight.TryGetValue(tile, out bool blocks))
            {
                blocks = _tiles.TryGetOccupancy(new TileCoord(_mapId, tile.x, tile.y), out TileOccupancy occupancy) && occupancy.BlocksVision;
                _blocksSight[tile] = blocks;
            }

            return blocks;
        }

        public static int Chebyshev(Vector2Int a, Vector2Int b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));

        /// <summary>
        /// Sorts a collider into the ladder; no handle when it is no target. Floors, walls, cables and pipes aren't
        /// targets; nor is a crystal. A body keeps its health so a later look can drop it once dead.
        /// </summary>
        private static Sorted Sort(Collider collider)
        {
            if (collider.GetComponentInParent<SupermatterCrystal>() != null)
                return default;

            TeslaCoil coil = collider.GetComponentInParent<TeslaCoil>();
            if (coil != null)
                return new Sorted(coil.Anchored ? SupermatterArcTargetKind.Coil : SupermatterArcTargetKind.Machine, coil, null);

            GroundingRod rod = collider.GetComponentInParent<GroundingRod>();
            if (rod != null)
                return new Sorted(rod.Anchored ? SupermatterArcTargetKind.Rod : SupermatterArcTargetKind.Machine, rod, null);

            Entity entity = collider.GetComponentInParent<Entity>();
            if (entity != null)
            {
                HumanHealthController health = entity.GetComponentInChildren<HumanHealthController>();
                return health != null ? new Sorted(SupermatterArcTargetKind.Living, entity, health) : default;
            }

            Item item = collider.GetComponentInParent<Item>();
            if (item != null)
                return new Sorted(SupermatterArcTargetKind.Object, item, null);

            PlacedTileObject placed = collider.GetComponentInParent<PlacedTileObject>();
            if (placed == null || !IsStanding(placed.Layer))
                return default;

            return new Sorted(placed.TryGetComponent(out Electricity.IElectricDevice _) ? SupermatterArcTargetKind.Machine : SupermatterArcTargetKind.Object,
                placed, null);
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

        /// <summary>What a collider is to an arc: its handle and rung, and the body's health for a living one.</summary>
        private readonly struct Sorted
        {
            public Sorted(SupermatterArcTargetKind kind, Component handle, HumanHealthController health)
            {
                Kind = kind;
                Handle = handle;
                Health = health;
            }

            public SupermatterArcTargetKind Kind { get; }

            public Component Handle { get; }

            public HumanHealthController Health { get; }
        }
    }
}
