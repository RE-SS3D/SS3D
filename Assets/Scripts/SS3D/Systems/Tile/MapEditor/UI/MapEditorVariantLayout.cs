using System;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>One variant's cell inside a family slot: its top-left corner and side, in pixels from the slot's inner corner.</summary>
    public readonly struct MapEditorVariantCell
    {
        public MapEditorVariantCell(float x, float y, float size)
        {
            X = x;
            Y = y;
            Size = size;
        }

        public float X { get; }
        public float Y { get; }
        public float Size { get; }
    }

    /// <summary>
    /// Where a family's variants sit inside its one palette slot: an even count in a square-ish grid (2 side by side,
    /// 4 as 2 × 2, 6 as 3 × 2), an odd count round a circle (3 as a triangle, 5 as a pentagon), so the arrangement
    /// tells at a glance how many there are. Pure arithmetic: the view only places elements where this says.
    /// </summary>
    public static class MapEditorVariantLayout
    {
        /// <summary>Space kept clear of the slot's edge.</summary>
        public const float Margin = 4f;

        /// <summary>Space between neighbouring cells.</summary>
        public const float Gap = 3f;

        /// <summary>Whether <paramref name="count"/> variants are drawn round a circle rather than in a grid.</summary>
        public static bool IsRing(int count) => count >= 3 && count % 2 == 1;

        /// <param name="count">How many variants the family has.</param>
        /// <param name="inner">The slot's inner side, in pixels.</param>
        public static MapEditorVariantCell[] Layout(int count, float inner)
        {
            if (count <= 0)
                return Array.Empty<MapEditorVariantCell>();

            float free = inner - 2f * Margin;
            if (count == 1)
                return new[] { new MapEditorVariantCell(Margin, Margin, free) };

            return IsRing(count) ? Ring(count, inner) : Grid(count, inner);
        }

        private static MapEditorVariantCell[] Grid(int count, float inner)
        {
            int columns = Mathf.CeilToInt(Mathf.Sqrt(count));
            int rows = Mathf.CeilToInt(count / (float)columns);
            float free = inner - 2f * Margin;
            float size = Mathf.Floor(Mathf.Min(
                (free - (columns - 1) * Gap) / columns,
                (free - (rows - 1) * Gap) / rows));

            float height = rows * size + (rows - 1) * Gap;
            float top = (inner - height) * 0.5f;
            MapEditorVariantCell[] cells = new MapEditorVariantCell[count];
            for (int index = 0; index < count; index++)
            {
                int row = index / columns;
                int column = index % columns;
                // A short last row sits in the middle rather than against the left edge.
                int inRow = row == rows - 1 ? count - row * columns : columns;
                float rowWidth = inRow * size + (inRow - 1) * Gap;
                float left = (inner - rowWidth) * 0.5f;
                cells[index] = new MapEditorVariantCell(left + column * (size + Gap), top + row * (size + Gap), size);
            }

            return cells;
        }

        private static MapEditorVariantCell[] Ring(int count, float inner)
        {
            // The cells are squares, so two neighbours clear each other when they are a cell and a gap apart along either
            // axis, not merely when their centres are: the biggest cell for which every pair does, on a ring as wide as fits.
            float[] xs = new float[count];
            float[] ys = new float[count];
            float size = 8f;
            for (float candidate = Mathf.Floor(inner * 0.45f); candidate >= 8f; candidate -= 1f)
            {
                PlaceOnRing(count, inner, candidate, xs, ys);
                if (ClearOfEachOther(xs, ys, candidate))
                {
                    size = candidate;
                    break;
                }
            }

            PlaceOnRing(count, inner, size, xs, ys);

            // A triangle or pentagon is lopsided about its circle's centre: centre what is drawn.
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            for (int index = 0; index < count; index++)
            {
                minX = Mathf.Min(minX, xs[index]);
                maxX = Mathf.Max(maxX, xs[index] + size);
                minY = Mathf.Min(minY, ys[index]);
                maxY = Mathf.Max(maxY, ys[index] + size);
            }

            float shiftX = (inner - (maxX - minX)) * 0.5f - minX;
            float shiftY = (inner - (maxY - minY)) * 0.5f - minY;
            MapEditorVariantCell[] cells = new MapEditorVariantCell[count];
            for (int index = 0; index < count; index++)
                cells[index] = new MapEditorVariantCell(xs[index] + shiftX, ys[index] + shiftY, size);

            return cells;
        }

        /// <summary>The top-left corners of <paramref name="count"/> cells of <paramref name="size"/> round the widest ring that fits, from the top, clockwise.</summary>
        private static void PlaceOnRing(int count, float inner, float size, float[] xs, float[] ys)
        {
            float radius = inner * 0.5f - size * 0.5f - Margin;
            for (int index = 0; index < count; index++)
            {
                float angle = -Mathf.PI * 0.5f + 2f * Mathf.PI * index / count;
                xs[index] = inner * 0.5f + radius * Mathf.Cos(angle) - size * 0.5f;
                ys[index] = inner * 0.5f + radius * Mathf.Sin(angle) - size * 0.5f;
            }
        }

        private static bool ClearOfEachOther(float[] xs, float[] ys, float size)
        {
            for (int first = 0; first < xs.Length; first++)
            {
                for (int second = first + 1; second < xs.Length; second++)
                {
                    float along = Mathf.Max(Mathf.Abs(xs[first] - xs[second]), Mathf.Abs(ys[first] - ys[second]));
                    if (along < size + Gap)
                        return false;
                }
            }

            return true;
        }
    }
}
