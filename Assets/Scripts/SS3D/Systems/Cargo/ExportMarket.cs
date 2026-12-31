using System;
using System.Collections.Generic;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// How far each export price has fallen this round (cargo.md §7, /tg/ <c>k_elasticity</c>): every one sold takes its
    /// row's drop off the price, which climbs back over the row's recovery time. Plain C# so the rules are
    /// EditMode-testable; one <see cref="Shared"/> instance per server, reset when the round changes.
    /// </summary>
    public sealed class ExportMarket
    {
        public static readonly ExportMarket Shared = new();

        private readonly Dictionary<string, Standing> _standings = new();
        private int _roundId = int.MinValue;
        private int _seconds;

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

        /// <summary>Brings the market to this moment of this round; another round starts at full prices.</summary>
        public void Sync(int roundId, int roundSeconds)
        {
            if (roundId != _roundId)
            {
                _roundId = roundId;
                _standings.Clear();
            }

            _seconds = roundSeconds;
        }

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
            if (row.Drop > 0f && amount > 0)
            {
                _standings[row.Id] = new Standing(Math.Max(0f, ShareOf(row) - (amount * row.Drop)), _seconds);
            }
        }

        /// <summary>The market as it stands, to try a sale on: what it would pay, with the prices left where they are.</summary>
        public ExportMarket Copy()
        {
            ExportMarket copy = new() { _roundId = _roundId, _seconds = _seconds };
            foreach (KeyValuePair<string, Standing> standing in _standings)
            {
                copy._standings.Add(standing.Key, standing.Value);
            }

            return copy;
        }
    }
}
