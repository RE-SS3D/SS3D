using System;
using System.Collections.Generic;
using UnityEngine;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>A bounty handed out: what it came to when it was drawn, and how far along it is.</summary>
    public sealed class Bounty
    {
        /// <summary>/tg/ <c>get_bounty_reward</c>: what a high priority one pays over the others.</summary>
        public const float HighPriorityPay = 1.5f;

        /// <summary>/tg/ <c>CIV_BOUNTY_SPLIT</c>: the part of it that goes to whoever did it.</summary>
        public const float DoerShare = 0.3f;

        private readonly Dictionary<uint, int> _contributions = new();
        private readonly int _reward;

        public Bounty(BountyRow row, string name, string description, int reward, int required)
        {
            Row = row;
            Name = name;
            Description = description;
            Required = required;
            _reward = reward;
        }

        public BountyRow Row { get; }

        public string Name { get; }

        public string Description { get; }

        /// <summary>The chemical wanted, by its registry index; none unless it is one.</summary>
        public ushort Reagent { get; set; } = ReagentRegistry.None;

        /// <summary>The walk to do; null unless it is a patrol.</summary>
        public PatrolWalk Patrol { get; set; }

        public bool HighPriority { get; set; }

        public int Required { get; }

        public int Shipped { get; private set; }

        /// <summary>What Central pays for it, the crew's part included.</summary>
        public int Reward => HighPriority ? Mathf.RoundToInt(_reward * HighPriorityPay) : _reward;

        /// <summary>What it is worth to whoever does it.</summary>
        public int Payout => Mathf.RoundToInt(Reward * DoerShare);

        /// <summary>How much of it each crew record brought.</summary>
        public IReadOnlyDictionary<uint, int> Contributions => _contributions;

        /// <summary>How far along it is, of <see cref="Required"/>.</summary>
        public int Progress => Patrol != null ? Math.Min(Patrol.Walked, Required) : Shipped;

        public bool IsDone => Progress >= Required;

        /// <summary>"2/5", with the unit for what isn't pieces.</summary>
        public string Quantity => Patrol != null ? $"{Progress}/{Required} meters"
            : Row.Kind == BountyKind.Reagent ? $"{Shipped}/{Required} mL" : $"{Shipped}/{Required}";

        /// <summary>Counts what <paramref name="from"/> sent; past what was asked for counts for the sender but not the bounty.</summary>
        public void Ship(uint from, int amount)
        {
            if (amount > 0)
            {
                Shipped = Math.Min(Required, Shipped + amount);
                _contributions[from] = _contributions.GetValueOrDefault(from) + amount;
            }
        }
    }

    /// <summary>
    /// The walk of a patrol (/tg/ <c>datum/bounty/patrol</c>): tiles of one area, each counting up to three times, so walking
    /// between two of them isn't enough and a small room still is.
    /// </summary>
    public sealed class PatrolWalk
    {
        private const int CountsPerTile = 3;
        private const int Quarters = 4;

        private readonly Dictionary<Vector2Int, int> _steps = new();
        private readonly int _required;
        private Vector2Int? _last;
        private int _told = -1;

        public PatrolWalk(ushort area, int required)
        {
            Area = area;
            _required = required;
        }

        /// <summary>The area to walk.</summary>
        public ushort Area { get; }

        /// <summary>Metres so far.</summary>
        public int Walked { get; private set; }

        /// <summary>
        /// The card is on <paramref name="tile"/>, in the area or not. Gives what the card says of it, or null: at the first
        /// step, at every quarter and at the end.
        /// </summary>
        public string Step(Vector2Int tile, bool inArea)
        {
            if (tile == _last)
            {
                return null;
            }

            _last = tile;
            if (!inArea || Walked >= _required || _steps.GetValueOrDefault(tile) >= CountsPerTile)
            {
                return null;
            }

            _steps[tile] = _steps.GetValueOrDefault(tile) + 1;
            Walked++;
            int quarter = Walked * Quarters / _required;
            if (_told < 0)
            {
                _told = 0;
                return $"Patrol started. Travel {_required} meters in the area to complete your patrol.";
            }

            if (quarter <= _told)
            {
                return null;
            }

            _told = quarter;
            return quarter >= Quarters
                ? "Patrol complete. Return to the bounty terminal to claim your reward."
                : $"Patrol {quarter * 100 / Quarters}% complete.";
        }
    }
}
