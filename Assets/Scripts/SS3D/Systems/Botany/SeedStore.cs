using System.Collections.Generic;

namespace SS3D.Systems.Botany
{
    /// <summary>One pile in a seed extractor: seeds with the very same genes, and how many packets of them.</summary>
    public struct SeedPile
    {
        /// <summary>Its number in this store, never used twice, so a press on a screen a moment old can't take another's.</summary>
        public int Id;

        public SeedGenome Genome;
        public int Count;
    }

    /// <summary>What a seed extractor keeps (botany.md §7; /tg/ <c>seed_extractor.dm</c>'s piles).</summary>
    public sealed class SeedStore
    {
        /// <summary>The most packets it holds.</summary>
        public const int Capacity = 1000;

        private readonly List<SeedPile> _piles = new();
        private int _lastId;

        public IReadOnlyList<SeedPile> Piles => _piles;

        /// <summary>Packets in it, over all piles.</summary>
        public int Count { get; private set; }

        /// <summary>Puts up to <paramref name="packets"/> packets in. Returns how many fitted.</summary>
        public int Add(in SeedGenome genome, int packets)
        {
            int fits = System.Math.Min(packets, Capacity - Count);
            if (genome.IsNone || fits <= 0)
            {
                return 0;
            }

            Count += fits;
            for (int i = 0; i < _piles.Count; i++)
            {
                SeedPile pile = _piles[i];
                if (pile.Genome.SameAs(genome))
                {
                    pile.Count += fits;
                    _piles[i] = pile;
                    return fits;
                }
            }

            _piles.Add(new SeedPile { Id = ++_lastId, Genome = genome, Count = fits });
            return fits;
        }

        /// <summary>Takes one packet from the pile numbered <paramref name="id"/>. False when it has none left.</summary>
        public bool TryTake(int id, out SeedGenome genome)
        {
            for (int i = 0; i < _piles.Count; i++)
            {
                SeedPile pile = _piles[i];
                if (pile.Id != id)
                {
                    continue;
                }

                genome = pile.Genome;
                Count--;
                pile.Count--;
                if (pile.Count > 0)
                {
                    _piles[i] = pile;
                }
                else
                {
                    _piles.RemoveAt(i);
                }

                return true;
            }

            genome = default;
            return false;
        }
    }
}
