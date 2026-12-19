using System.Collections.Generic;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Which parts an RPED swaps (/tg/ <c>exchange_parts</c> with <c>get_sorted_parts</c>): each installed part goes out for the
    /// highest-grade part of its own family the RPED carries, and only if that part is strictly better. Each carried part
    /// is used once. Pure, so EditMode checks it.
    /// </summary>
    public static class PartExchange
    {
        public readonly struct Swap
        {
            /// <summary>Index into the installed list.</summary>
            public readonly int Installed;

            /// <summary>Index into the available list.</summary>
            public readonly int Available;

            public Swap(int installed, int available)
            {
                Installed = installed;
                Available = available;
            }
        }

        public static List<Swap> Plan(IReadOnlyList<string> installed, IReadOnlyList<string> available)
        {
            List<Swap> swaps = new();
            if (installed == null || available == null)
            {
                return swaps;
            }

            bool[] used = new bool[available.Count];
            for (int i = 0; i < installed.Count; i++)
            {
                if (!StockPartCatalog.TryGet(installed[i], out StockPartInfo current))
                {
                    continue;
                }

                int best = -1;
                int bestTier = current.Tier;
                for (int j = 0; j < available.Count; j++)
                {
                    if (used[j] || !StockPartCatalog.TryGet(available[j], out StockPartInfo candidate)
                        || candidate.Family != current.Family || candidate.Tier <= bestTier)
                    {
                        continue;
                    }

                    best = j;
                    bestTier = candidate.Tier;
                }

                if (best >= 0)
                {
                    used[best] = true;
                    swaps.Add(new Swap(i, best));
                }
            }

            return swaps;
        }

        /// <summary>
        /// For a frame: which carried parts fill its empty slots, best grade first. <paramref name="missing"/> is each slot
        /// key (a family's basic part) and how many it still needs. Returns indices into <paramref name="available"/>.
        /// </summary>
        public static List<int> PlanFill(IReadOnlyList<(string SlotKey, int Count)> missing, IReadOnlyList<string> available)
        {
            List<int> picks = new();
            if (missing == null || available == null)
            {
                return picks;
            }

            bool[] used = new bool[available.Count];
            foreach ((string slotKey, int count) in missing)
            {
                for (int n = 0; n < count; n++)
                {
                    int best = -1;
                    int bestTier = 0;
                    for (int j = 0; j < available.Count; j++)
                    {
                        if (used[j] || !StockPartCatalog.TryGet(available[j], out StockPartInfo candidate)
                            || StockPartCatalog.SlotKey(available[j]) != slotKey || candidate.Tier <= bestTier)
                        {
                            continue;
                        }

                        best = j;
                        bestTier = candidate.Tier;
                    }

                    if (best < 0)
                    {
                        break;
                    }

                    used[best] = true;
                    picks.Add(best);
                }
            }

            return picks;
        }
    }
}
