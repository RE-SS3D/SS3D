using System;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Keeps a creature's body out of solid tiles: its middle never enters one, and its nose and tail ease out of one it has
    /// swung into. Asks the tile grid, not physics, so walls, windows and shut doors stop it and tables don't (npcs.md §4).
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
        public static Vector3 Keep(Vector3 position, Vector3 forward, float radius, float maxTrim, Func<Vector2Int, bool> isOpen)
        {
            Vector3 trim = PushOut(position, position + (forward * NoseAhead), NoseRadius, isOpen)
                + PushOut(position, position - (forward * TailBehind), TailRadius, isOpen);
            position += Vector3.ClampMagnitude(trim, maxTrim);

            // The middle last, so no trim carries it into a wall; twice, for the corner between two.
            position += PushOut(position, position, radius, isOpen);
            return position + PushOut(position, position, radius, isOpen);
        }

        /// <summary>How far to move a circle so it clears every solid tile it overlaps.</summary>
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
                    // The tile its middle is in never throws it out: a door may have shut on it.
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
