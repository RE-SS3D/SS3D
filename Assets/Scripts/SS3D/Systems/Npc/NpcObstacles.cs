using SS3D.Core;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// What a creature can bite through to reach its prey, and how many bites each takes (npcs.md §5). /tg/ carp attack a
    /// closed airlock, a firedoor, a window or a grille in their way (<c>carp.dm</c> <c>allowed_obstacle_targets</c>,
    /// <c>attack_obstacles.dm</c>) with <c>obj_damage</c> 50, less the target's melee armour. Here each bite takes
    /// the same share of the target's integrity, so the count matches /tg/ whatever our integrity numbers are. A window's
    /// empty frame doesn't stop a carp at all, so only the glass is bitten. Walls, girders and anything indestructible are
    /// never bitten. Furniture isn't in the way: a flyer goes over it.
    /// </summary>
    public static class NpcObstacles
    {
        /// <summary>/tg/ airlock: 300 integrity, melee armour 30, so 35 a bite.</summary>
        public const int DoorBites = 9;

        /// <summary>/tg/ firedoor: 300 integrity, melee armour 10, so 45 a bite.</summary>
        public const int FirelockBites = 7;

        /// <summary>/tg/ window: 50 integrity, melee armour 50, so 25 a bite.</summary>
        public const int WindowBites = 2;

        /// <summary>/tg/ reinforced window: 75 integrity, melee armour 80, so 10 a bite.</summary>
        public const int ReinforcedWindowBites = 8;

        /// <summary>One bite at what's in the way this often (s): /tg/ <c>attack_obstructions</c> <c>time_between_perform</c>.</summary>
        public const float BiteSeconds = 2f;

        /// <summary>Bites to break <paramref name="so"/> from whole, or 0 when a creature can't bite through it.</summary>
        public static int BitesToBreak(TileObjectSo so)
        {
            if (so == null || so.indestructible)
            {
                return 0;
            }

            if (so.layer == TileLayer.Firelock)
            {
                return FirelockBites;
            }

            if (so.layer != TileLayer.Turf)
            {
                return 0;
            }

            if (so.genericType == TileObjectGenericType.Door)
            {
                return DoorBites;
            }

            // An empty frame isn't in a flyer's way (NavWalkability), so it is never bitten.
            if (WindowFrameRules.IsEmptyFrame(so.NameString))
            {
                return 0;
            }

            if (TileOccupancyEvaluator.IsWindowName(so.NameString))
            {
                return so.reinforced ? ReinforcedWindowBites : WindowBites;
            }

            return 0;
        }

        /// <summary>Structural force of one bite: a share of the whole, a hair over, so the last bite breaks it.</summary>
        public static float ForcePerBite(float maxIntegrity, int bites) => bites <= 0 ? 0f : (maxIntegrity / bites) * 1.001f;

        /// <summary>
        /// The piece a bite at <paramref name="coord"/> lands on, and the bites that piece takes from whole: a shut firelock
        /// before the airlock inside it, a glazed window's glass before its frame (<see cref="StructuralHitResolver"/>).
        /// False when the piece hit is nothing a creature can bite through.
        /// </summary>
        public static bool TryGetBiteTarget(ITileQueryService query, TileCoord coord, out StructuralHitTarget target, out int bites)
        {
            bites = 0;
            if (!StructuralHitResolver.TryResolve(query, coord, default, Vector3.zero, out target))
            {
                return false;
            }

            bites = BitesToBreak(target.Placed.tileObjectSO);
            return bites > 0;
        }

        /// <summary>Server: one bite at whatever stands in <paramref name="cell"/>. False when there's nothing it can bite.</summary>
        public static bool TryBite(NpcNavigator navigator, Vector2Int cell)
        {
            ITileQueryService query = navigator.Query;
            if (query == null || !navigator.TryGetTile(cell, out TileCoord coord)
                || !TryGetBiteTarget(query, coord, out StructuralHitTarget target, out int bites)
                || !SubSystems.TryGet(out StructuralDamageSubSystem structural))
            {
                return false;
            }

            // Sized from the piece the bite lands on, so a firelock in front of an airlock takes its own count.
            float force = ForcePerBite(StructuralIntegrityRules.ResolveMaxIntegrity(target.Placed.tileObjectSO), bites);
            return structural.TryApplyStructuralDamage(coord, force, StructuralDamageSource.Creature,
                kind: StructuralDamageKind.Slash);
        }
    }
}
