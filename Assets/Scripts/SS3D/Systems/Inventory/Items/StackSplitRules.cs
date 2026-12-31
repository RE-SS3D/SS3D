using System.Collections.Generic;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>What can be taken off a stack at once (inventory-storage.md §5). Pure, so EditMode tests can check it.</summary>
    public static class StackSplitRules
    {
        /// <summary>The amounts offered besides half, smallest first.</summary>
        private static readonly int[] Steps = { 1, 5, 10 };

        /// <summary>Half the stack, the smaller half of an odd one.</summary>
        public static int Half(int count) => count / 2;

        /// <summary>The amounts a stack of <paramref name="count"/> offers: each less than all of it, half last, none twice.</summary>
        public static List<int> AmountsFor(int count)
        {
            List<int> amounts = new();
            foreach (int step in Steps)
            {
                if (step < count)
                {
                    amounts.Add(step);
                }
            }

            int half = Half(count);
            if (half > 0 && !amounts.Contains(half))
            {
                amounts.Add(half);
            }

            return amounts;
        }

        /// <summary>Some comes off and some stays.</summary>
        public static bool CanTake(int count, int amount) => amount > 0 && amount < count;
    }
}
