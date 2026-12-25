using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>The tiles around a walker, as its local step needs them. The live one reads the navigator; tests fake it.</summary>
    public interface INpcArea
    {
        /// <summary>A walker can stand there now: floor, no wall, shut door or solid furniture.</summary>
        bool CanStand(Vector2Int cell);

        /// <summary>A door stands there, open or shut.</summary>
        bool IsDoor(Vector2Int cell);

        /// <summary>Something stands between two tiles that share a side (a glass pane), though both are open.</summary>
        bool IsSealed(Vector2Int cell, Vector2Int beside) => false;
    }

    /// <summary>
    /// One step to a neighbouring tile, without A* (npcs.md §8): pets and vermin potter and run off this way, so they cost
    /// the path budget nothing. 8-connected, and a diagonal needs both tiles beside it free, as <c>GridPathfinder</c>.
    /// </summary>
    public static class NpcLocalStep
    {
        private static readonly Vector2Int[] Steps =
        {
            new(0, 1), new(1, 0), new(0, -1), new(-1, 0),
            new(1, 1), new(1, -1), new(-1, -1), new(-1, 1),
        };

        public static Vector2Int Cell(Vector3 world) => new(Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.z));

        public static Vector3 World(Vector2Int cell) => new(cell.x, 0f, cell.y);

        /// <summary>A door's tile, or one beside it (not diagonally): where a pet doesn't settle (npcs.md §8).</summary>
        public static bool IsByDoor(INpcArea area, Vector2Int cell)
        {
            if (area.IsDoor(cell))
            {
                return true;
            }

            for (int i = 0; i < 4; i++)
            {
                if (area.IsDoor(cell + Steps[i]))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool CanStep(INpcArea area, Vector2Int from, Vector2Int to)
        {
            if (!area.CanStand(to) || IsSealedStep(area, from, to))
            {
                return false;
            }

            Vector2Int step = to - from;
            return step.x == 0 || step.y == 0
                || (area.CanStand(new Vector2Int(to.x, from.y)) && area.CanStand(new Vector2Int(from.x, to.y)));
        }

        /// <summary>
        /// Whether a glass pane stands in the way of one step. A diagonal needs both ways round the corner clear, as
        /// <c>GridPathfinder</c>.
        /// </summary>
        public static bool IsSealedStep(INpcArea area, Vector2Int from, Vector2Int to)
        {
            Vector2Int step = to - from;
            if (step.x == 0 || step.y == 0)
            {
                return area.IsSealed(from, to);
            }

            Vector2Int sideX = new(to.x, from.y);
            Vector2Int sideY = new(from.x, to.y);
            return area.IsSealed(from, sideX) || area.IsSealed(sideX, to) || area.IsSealed(from, sideY) || area.IsSealed(sideY, to);
        }

        /// <summary>
        /// The neighbour that takes it furthest from <paramref name="danger"/>, if any is further than where it stands.
        /// None: it's cornered.
        /// </summary>
        public static bool TryStepAway(INpcArea area, Vector2Int here, Vector3 danger, bool avoidDoors, out Vector2Int next)
        {
            next = here;
            float best = Flat(World(here) - danger);
            bool found = false;
            for (int i = 0; i < Steps.Length; i++)
            {
                Vector2Int cell = here + Steps[i];
                if (!CanStep(area, here, cell) || (avoidDoors && IsByDoor(area, cell)))
                {
                    continue;
                }

                float distance = Flat(World(cell) - danger);
                if (distance > best + 0.01f)
                {
                    best = distance;
                    next = cell;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>A free neighbour picked by <paramref name="roll"/> (uniform in [0, 1)) among those it may step to.</summary>
        public static bool TryStepRandom(INpcArea area, Vector2Int here, double roll, bool avoidDoors, out Vector2Int next)
        {
            int count = 0;
            for (int i = 0; i < Steps.Length; i++)
            {
                if (Allowed(area, here, here + Steps[i], avoidDoors))
                {
                    count++;
                }
            }

            next = here;
            if (count == 0)
            {
                return false;
            }

            int pick = Mathf.Min(count - 1, (int)(roll * count));
            for (int i = 0; i < Steps.Length; i++)
            {
                if (Allowed(area, here, here + Steps[i], avoidDoors) && pick-- == 0)
                {
                    next = here + Steps[i];
                    return true;
                }
            }

            return false;
        }

        private static bool Allowed(INpcArea area, Vector2Int here, Vector2Int cell, bool avoidDoors) =>
            CanStep(area, here, cell) && !(avoidDoors && IsByDoor(area, cell));

        private static float Flat(Vector3 v) => Mathf.Sqrt((v.x * v.x) + (v.z * v.z));
    }
}
