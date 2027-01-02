using System;
using System.Collections.Generic;

namespace SS3D.Systems.Cargo
{
    /// <summary>The coupons put in an ordering console (/tg/ <c>loaded_coupons</c>): each takes its share off one order of its pack.</summary>
    public sealed class CargoCoupons
    {
        /// <summary>/tg/ <c>GLOB.pack_discount_odds</c>, by <see cref="CouponRarity"/>.</summary>
        private static readonly int[] RarityOdds = { 0, 45, 4, 1 };

        /// <summary>/tg/ <c>GLOB.discount_odds</c> as (percent off, weight), without its one that curses whoever tears it off.</summary>
        private static readonly (int Percent, int Odds)[] DiscountOdds = { (10, 4), (15, 8), (20, 10), (25, 8), (50, 4) };

        private readonly List<(string PackId, int Percent)> _loaded = new();

        /// <summary>
        /// Draws what a new coupon is for and how much it takes off: first how rare a pack, then one of those alike.
        /// <paramref name="below"/> gives a random whole number from 0 to less than its argument. False when no pack has coupons.
        /// </summary>
        public static bool TryDraw(IReadOnlyList<SupplyPack> packs, Func<int, int> below, out SupplyPack pack, out int percent)
        {
            pack = null;
            percent = 0;
            List<SupplyPack>[] byRarity = new List<SupplyPack>[RarityOdds.Length];
            int total = 0;
            foreach (SupplyPack sold in packs)
            {
                int rarity = (int)sold.Coupons;
                if (byRarity[rarity] == null)
                {
                    byRarity[rarity] = new List<SupplyPack>();
                    total += RarityOdds[rarity];
                }

                byRarity[rarity].Add(sold);
            }

            if (total == 0)
            {
                return false;
            }

            int roll = below(total);
            for (int i = 0; i < byRarity.Length && pack == null; i++)
            {
                if (byRarity[i] != null && (roll -= RarityOdds[i]) < 0)
                {
                    pack = byRarity[i][below(byRarity[i].Count)];
                }
            }

            int all = 0;
            foreach ((int _, int odds) in DiscountOdds)
            {
                all += odds;
            }

            roll = below(all);
            foreach ((int off, int odds) in DiscountOdds)
            {
                if ((roll -= odds) < 0)
                {
                    percent = off;
                    break;
                }
            }

            return true;
        }

        public void Load(string packId, int percent) => _loaded.Add((packId, percent));

        /// <summary>What the next order of this pack would have taken off, in percent; 0 without a coupon for it.</summary>
        public int Next(string packId) => _loaded.Find(coupon => coupon.PackId == packId).Percent;

        /// <summary>Uses up a coupon for this pack, the first put in. 0 without one.</summary>
        public int Take(string packId)
        {
            int at = _loaded.FindIndex(coupon => coupon.PackId == packId);
            if (at < 0)
            {
                return 0;
            }

            int percent = _loaded[at].Percent;
            _loaded.RemoveAt(at);
            return percent;
        }
    }
}
