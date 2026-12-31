using System;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Keeps a creature's body out of solid tiles: its middle never enters one, and its nose and tail ease out of one it has
    /// swung into. Asks the tile grid, not physics, so walls, windows and shut doors stop it and tables don't (npcs.md §4). A
    /// glass pane stands between two open tiles, so it holds the body off that side alone.
    /// </summary>
    public static class NpcClearance
    {
        private const float HalfTile = 0.5f;

        /// <summary>The nose and tail as circles along the body: metres ahead of the middle, and radius.</summary>
        private const float NoseAhead = 0.3f;
        private const float NoseRadius = 0.2f;
        private const float TailBehind = 0.5f;
        private const float TailRadius = 0.15f;

        /// <param name="maxTrim">The most the nose and tail may move the body now; in a corridor it can't fit both.</param>
        /// <param name="isSealed">Whether a glass pane stands between two tiles that share a side; null: there are none.</param>
        /// <param name="from">Where its middle was before this move: the side of a pane it stays on, and the one tile that
        /// never throws it out. Leave it out only when the body hasn't moved.</param>
        public static Vector3 Keep(Vector3 position, Vector3 forward, float radius, float maxTrim, Func<Vector2Int, bool> isOpen,
            Func<Vector2Int, Vector2Int, bool> isSealed = null, Vector3? from = null)
        {
            // Off the panes first, so the nose and tail are trimmed to the side it really is on.
            Vector3 start = from ?? position;
            position += PushOffPanes(start, position, radius, isSealed);
            Vector3 nose = position + (forward * NoseAhead);
            Vector3 tail = position - (forward * TailBehind);
            Vector3 trim = PushOut(start, nose, NoseRadius, isOpen) + PushOut(start, tail, TailRadius, isOpen)
                + PushOffPanes(position, nose, NoseRadius, isSealed) + PushOffPanes(position, tail, TailRadius, isSealed);
            position += Vector3.ClampMagnitude(trim, maxTrim);

            // The middle last, so no trim carries it into a wall; twice, for the corner between two.
            for (int i = 0; i < 2; i++)
            {
                position += PushOut(start, position, radius, isOpen);
                position += PushOffPanes(start, position, radius, isSealed);
            }

            return position;
        }

        /// <summary>
        /// How far to move a circle so it clears every pane it overlaps or was carried through on its way from
        /// <paramref name="side"/>.
        /// </summary>
        private static Vector3 PushOffPanes(Vector3 side, Vector3 at, float radius, Func<Vector2Int, Vector2Int, bool> isSealed)
        {
            if (isSealed == null)
            {
                return Vector3.zero;
            }

            Vector3 moved = at;
            int minX = Mathf.RoundToInt(Mathf.Min(side.x, at.x) - radius), maxX = Mathf.RoundToInt(Mathf.Max(side.x, at.x) + radius);
            int minZ = Mathf.RoundToInt(Mathf.Min(side.z, at.z) - radius), maxZ = Mathf.RoundToInt(Mathf.Max(side.z, at.z) + radius);
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    Vector2Int cell = new(x, z);
                    if (x < maxX && isSealed(cell, new Vector2Int(x + 1, z)))
                    {
                        PushOffPane(ref moved.x, ref moved.z, side.x, side.z, x + HalfTile, z, radius);
                    }

                    if (z < maxZ && isSealed(cell, new Vector2Int(x, z + 1)))
                    {
                        PushOffPane(ref moved.z, ref moved.x, side.z, side.x, z + HalfTile, x, radius);
                    }
                }
            }

            return moved - at;
        }

        /// <summary>
        /// One pane, a tile long, on the line <paramref name="line"/>: <c>across</c> runs through it and <c>along</c> beside it.
        /// </summary>
        private static void PushOffPane(ref float across, ref float along, float sideAcross, float sideAlong, float line, float middle, float radius)
        {
            float hand = sideAcross >= line ? 1f : -1f;
            if ((across - line) * hand < 0f)
            {
                // The far side: straight through the pane, or round its end, which is fine.
                float crossedAt = Mathf.Lerp(sideAlong, along, (line - sideAcross) / (across - sideAcross));
                if (Mathf.Abs(crossedAt - middle) <= HalfTile)
                {
                    across = line + (hand * radius);
                    return;
                }
            }

            float dAcross = across - line;
            float dAlong = along - Mathf.Clamp(along, middle - HalfTile, middle + HalfTile);
            float distance = Mathf.Sqrt((dAcross * dAcross) + (dAlong * dAlong));
            if (distance >= radius)
            {
                return;
            }

            if (distance <= 0.0001f)
            {
                across = line + (hand * radius);
                return;
            }

            float scale = (radius - distance) / distance;
            across += dAcross * scale;
            along += dAlong * scale;
        }

        /// <summary>
        /// How far to move a circle so it clears every solid tile it overlaps, but for the one <paramref name="middle"/>, the
        /// body's middle before the move, is in.
        /// </summary>
        private static Vector3 PushOut(Vector3 middle, Vector3 at, float radius, Func<Vector2Int, bool> isOpen)
        {
            Vector2Int home = new(Mathf.RoundToInt(middle.x), Mathf.RoundToInt(middle.z));
            Vector3 moved = at;
            int minX = Mathf.RoundToInt(at.x - radius), maxX = Mathf.RoundToInt(at.x + radius);
            int minZ = Mathf.RoundToInt(at.z - radius), maxZ = Mathf.RoundToInt(at.z + radius);
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    // The tile its middle was in never throws it out: a door may have shut on it. Not the tile it is in
                    // now: a step longer than its radius ends inside a wall, which must still throw it out.
                    if ((x == home.x && z == home.y) || isOpen(new Vector2Int(x, z)))
                    {
                        continue;
                    }

                    float dx = moved.x - Mathf.Clamp(moved.x, x - HalfTile, x + HalfTile);
                    float dz = moved.z - Mathf.Clamp(moved.z, z - HalfTile, z + HalfTile);
                    float distance = Mathf.Sqrt((dx * dx) + (dz * dz));
                    if (distance >= radius)
                    {
                        continue;
                    }

                    if (distance > 0.0001f)
                    {
                        float scale = (radius - distance) / distance;
                        moved.x += dx * scale;
                        moved.z += dz * scale;
                    }
                    else if (Mathf.Abs(middle.x - x) >= Mathf.Abs(middle.z - z))
                    {
                        moved.x = x + (Mathf.Sign(middle.x - x) * (HalfTile + radius));
                    }
                    else
                    {
                        moved.z = z + (Mathf.Sign(middle.z - z) * (HalfTile + radius));
                    }
                }
            }

            return moved - at;
        }
    }
}
