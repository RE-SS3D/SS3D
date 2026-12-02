using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>One line of the library's grid: a heading, a message, or a row of slots.</summary>
    internal sealed class PaletteRow
    {
        public string Heading;
        public string HeadingName;
        public string Message;

        /// <summary>The slots of a slot row (null for rooms, which are not catalog slots), with a builder each.</summary>
        public List<MapEditorPaletteSlot> Slots;
        public List<Func<VisualElement>> Builders;

        /// <summary>Pixels the row takes in a page.</summary>
        public float Height;
    }

    /// <summary>Splits the library's rows into pages: the grid never scrolls.</summary>
    internal static class MapEditorPaletteRows
    {
        /// <summary>
        /// Splits <paramref name="rows"/> into pages that each fit <paramref name="height"/>, returning each page's first
        /// row. A heading never ends a page on its own: it moves to the next, over the slots it names.
        /// </summary>
        public static List<int> Paginate(IReadOnlyList<PaletteRow> rows, float height)
        {
            List<int> starts = new() { 0 };
            float used = 0f;
            for (int index = 0; index < rows.Count; index++)
            {
                float rowHeight = rows[index].Height;
                if (used > 0f && used + rowHeight > height)
                {
                    int start = index;
                    float carried = 0f;
                    if (rows[index - 1].Heading != null && index - 1 > starts[starts.Count - 1])
                    {
                        start = index - 1;
                        carried = rows[index - 1].Height;
                    }

                    starts.Add(start);
                    used = carried;
                }

                used += rowHeight;
            }

            return starts;
        }

        /// <summary>The page holding <paramref name="selected"/>, or the first when it is not in the grid.</summary>
        public static int PageHolding(IReadOnlyList<PaletteRow> rows, IReadOnlyList<int> pageStarts, MapEditorCatalogEntry selected)
        {
            if (selected == null)
                return 0;

            for (int index = 0; index < rows.Count; index++)
            {
                if (rows[index].Slots == null || !rows[index].Slots.Any(slot => slot.IndexOf(selected) >= 0))
                    continue;

                int page = 0;
                for (int candidate = 0; candidate < pageStarts.Count; candidate++)
                {
                    if (pageStarts[candidate] <= index)
                        page = candidate;
                }

                return page;
            }

            return 0;
        }
    }
}
