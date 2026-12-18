using System;
using UnityEngine;

namespace SS3D.Systems.Vision
{
    /// <summary>
    /// The tile views' sight a quarter of a tile at a time (systems/fov.md Rooms), which the shader rounds its outline
    /// from. Each texel holds two bytes: whether it is in sight, and whether it is in your room, lit or dimmed.
    /// </summary>
    public static class VisionField
    {
        public const int TexelsPerTile = 4;

        /// <summary>
        /// Writes <paramref name="field"/>, two bytes a texel and row by row, from the grid <see cref="VisionRooms.Fill"/>
        /// wrote for a <paramref name="size"/> square.
        /// </summary>
        public static void Write(byte[] tiles, int size, byte[] field)
        {
            int width = size * TexelsPerTile;
            // Most of the square is out of sight, which is zero: only the rest is worked out, texel by texel.
            Array.Clear(field, 0, field.Length);
            for (int tile = 0; tile < size * size; tile++)
            {
                byte state = VisionRooms.State(tiles[tile]);
                if (state == VisionRooms.Unseen)
                    continue;

                int x = tile % size;
                int z = tile / size;
                // Only a wall, window or shut door in your room or your sight has sides that differ.
                bool split = (tiles[tile] & VisionRooms.Wall) != 0;

                for (int texel = 0; texel < TexelsPerTile * TexelsPerTile; texel++)
                {
                    int column = texel % TexelsPerTile;
                    int row = texel / TexelsPerTile;
                    if (split)
                    {
                        Vector2 point = new(x + ((column + 0.5f) / TexelsPerTile) - 0.5f, z + ((row + 0.5f) / TexelsPerTile) - 0.5f);
                        state = VisionRooms.StateAt(tiles, size, Vector2Int.zero, point);
                    }

                    int index = 2 * ((((z * TexelsPerTile) + row) * width) + (x * TexelsPerTile) + column);
                    field[index] = state == VisionRooms.Seen ? byte.MaxValue : byte.MinValue;
                    field[index + 1] = state != VisionRooms.Unseen ? byte.MaxValue : byte.MinValue;
                }
            }
        }
    }
}
