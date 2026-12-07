using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Editor.CodeEntropy
{
    /// <summary>
    /// Squarified treemap layout (Bruls, Huizing and van Wijk): tiles a rectangle with one rectangle per weight, area
    /// in proportion, kept as close to square as it can. Weights must come sorted largest first, and the largest
    /// lands top left.
    /// </summary>
    internal static class SquarifiedTreemap
    {
        public static Rect[] Layout(IReadOnlyList<float> weights, Rect bounds)
        {
            Rect[] rects = new Rect[weights.Count];
            float total = 0f;

            foreach (float weight in weights)
            {
                total += Math.Max(weight, 0f);
            }

            if (total <= 0f || bounds.width <= 0f || bounds.height <= 0f)
            {
                return rects;
            }

            float scale = bounds.width * bounds.height / total;
            Rect free = bounds;
            int rowStart = 0;

            while (rowStart < weights.Count)
            {
                float side = Math.Min(free.width, free.height);
                int rowEnd = rowStart + 1;
                float rowArea = Area(weights, rowStart, scale);
                float worst = Worst(rowArea, rowArea, rowArea, side);

                // Grow the row while the next tile makes its worst aspect ratio no worse.
                while (rowEnd < weights.Count)
                {
                    float area = Area(weights, rowEnd, scale);
                    float grown = Worst(rowArea + area, Area(weights, rowStart, scale), area, side);

                    if (grown > worst)
                    {
                        break;
                    }

                    worst = grown;
                    rowArea += area;
                    rowEnd++;
                }

                free = PlaceRow(weights, rowStart, rowEnd, rowArea, scale, free, rects, rowEnd == weights.Count);
                rowStart = rowEnd;
            }

            return rects;
        }

        private static float Area(IReadOnlyList<float> weights, int index, float scale)
        {
            return Math.Max(weights[index], 0f) * scale;
        }

        /// <summary>The worst aspect ratio in a row of total area <paramref name="sum"/> laid along <paramref name="side"/>.</summary>
        private static float Worst(float sum, float largest, float smallest, float side)
        {
            if (sum <= 0f || smallest <= 0f)
            {
                return float.MaxValue;
            }

            float sideSquared = side * side;
            float sumSquared = sum * sum;

            return Math.Max(sideSquared * largest / sumSquared, sumSquared / (sideSquared * smallest));
        }

        /// <summary>Lays a row against the free rectangle's shorter side and returns what is left.</summary>
        private static Rect PlaceRow(IReadOnlyList<float> weights, int start, int end, float rowArea, float scale,
            Rect free, Rect[] rects, bool isLastRow)
        {
            bool isColumn = free.width >= free.height;
            float side = isColumn ? free.height : free.width;
            float thickness = side > 0f ? rowArea / side : 0f;

            // The last row takes what rounding left of the free rectangle, so the tiles end on the bounds.
            if (isLastRow)
            {
                thickness = isColumn ? free.width : free.height;
            }
            float offset = 0f;

            for (int index = start; index < end; index++)
            {
                float length = thickness > 0f ? Area(weights, index, scale) / thickness : 0f;

                // The last tile takes what rounding left, so the row fills its side exactly.
                if (index == end - 1)
                {
                    length = side - offset;
                }

                rects[index] = isColumn
                    ? new Rect(free.x, free.y + offset, thickness, length)
                    : new Rect(free.x + offset, free.y, length, thickness);

                offset += length;
            }

            return isColumn
                ? new Rect(free.x + thickness, free.y, Math.Max(free.width - thickness, 0f), free.height)
                : new Rect(free.x, free.y + thickness, free.width, Math.Max(free.height - thickness, 0f));
        }
    }
}
