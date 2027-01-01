using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Cargo.Market;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// How far each export price has fallen this round (cargo.md §7, /tg/ <c>k_elasticity</c>): every one sold takes its
    /// row's drop off the price, which climbs back over the row's recovery time. Every few minutes some kinds of goods sell for a
    /// multiple of their price until the next ones are picked (/tg/ <c>update_boosted_exports</c>); only an appraisal tells. Plain C# so the rules are
    /// EditMode-testable; one <see cref="Shared"/> instance per server, reset when the round changes.
    /// </summary>
    public sealed class ExportMarket
    {
        [SessionScoped]
        public static readonly ExportMarket Shared = new();

        /// <summary>/tg/ <c>EXPORT_BOOST_MULT</c>.</summary>
        public const int BoostTimes = 3;

        /// <summary>/tg/'s economy tick, at which the boosted goods change.</summary>
        public const int BoostSeconds = 300;

        private const int FewestBoosts = 2;
        private const int MostBoosts = 4;

        private readonly Dictionary<string, Standing> _standings = new();
        private readonly HashSet<string> _boosted = new();
        private int _roundId = int.MinValue;
        private int _seconds;
        private int _boostTick;

        private readonly struct Standing
        {
            public readonly float Share;
            public readonly int AtSeconds;

            public Standing(float share, int atSeconds)
            {
                Share = share;
                AtSeconds = atSeconds;
            }
        }

        /// <summary>No goods are boosted while this is set, so that a test knows what things cost.</summary>
        public bool IsSteady { get; set; }

        /// <summary>What traded sheets go for, whatever the table says.</summary>
        public MaterialsMarket Materials { get; private set; } = new();

        /// <summary>
        /// Brings the market to this moment of this round; another round starts at full prices. The goods to boost are picked among
        /// <paramref name="rows"/>; without them none are.
        /// </summary>
        public void Sync(int roundId, int roundSeconds, IReadOnlyList<ExportRow> rows = null)
        {
            if (roundId != _roundId)
            {
                Reset();
                _roundId = roundId;
            }

            if (rows != null && !Materials.IsOpen)
            {
                Materials.Open(rows, roundSeconds);
            }

            _seconds = roundSeconds;
            int tick = roundSeconds / BoostSeconds;
            if (rows != null && tick != _boostTick)
            {
                _boostTick = tick;
                PickBoosts(rows);
            }
        }

        /// <summary>Full prices and no boosts, as at the start of a round. Round ids start again with each session, so the id alone doesn't tell.</summary>
        public void Reset()
        {
            _roundId = int.MinValue;
            _standings.Clear();
            _boosted.Clear();
            _boostTick = 0;
            Materials.Close();
        }

        /// <summary>How many times its price <paramref name="row"/> pays now, whatever it has fallen to.</summary>
        public int TimesOf(ExportRow row) => !IsSteady && _boosted.Contains(row.Id) ? BoostTimes : 1;

        /// <summary>What one of <paramref name="row"/> goes for before the rest is taken off: <paramref name="price"/>, or the market's.</summary>
        public float PriceOf(ExportRow row, float price) => !IsSteady && Materials.Find(row.Id) is { } good ? good.Price : price;

        /// <summary>The part of its full price <paramref name="row"/> pays now, 0 to 1.</summary>
        public float ShareOf(ExportRow row)
        {
            if (row.Drop <= 0f || !_standings.TryGetValue(row.Id, out Standing standing))
            {
                return 1f;
            }

            return Math.Min(1f, standing.Share + (Math.Max(0, _seconds - standing.AtSeconds) / row.RecoverySeconds));
        }

        /// <summary>Takes <paramref name="amount"/> of <paramref name="row"/> off the market.</summary>
        public void Sold(ExportRow row, int amount)
        {
            Materials.Sold(row, amount);
            if (row.Drop > 0f && amount > 0)
            {
                _standings[row.Id] = new Standing(Math.Max(0f, ShareOf(row) - (amount * row.Drop)), _seconds);
            }
        }

        /// <summary>The market as it stands, to try a sale on: what it would pay, with the prices left where they are.</summary>
        public ExportMarket Copy()
        {
            ExportMarket copy = new() { _roundId = _roundId, _seconds = _seconds, _boostTick = _boostTick, IsSteady = IsSteady, Materials = Materials.Copy() };
            copy._boosted.UnionWith(_boosted);
            foreach (KeyValuePair<string, Standing> standing in _standings)
            {
                copy._standings.Add(standing.Key, standing.Value);
            }

            return copy;
        }

        [SessionReset(StateScope.Session)]
        private static int Forget()
        {
            Shared.Reset();
            return 0;
        }

        private void PickBoosts(IReadOnlyList<ExportRow> rows)
        {
            _boosted.Clear();
            List<ExportRow> left = new(rows);
            for (int more = UnityEngine.Random.Range(FewestBoosts, MostBoosts + 1); more > 0 && left.Count > 0; more--)
            {
                int i = UnityEngine.Random.Range(0, left.Count);
                _boosted.Add(left[i].Id);
                left.RemoveAt(i);
            }
        }
    }
}
