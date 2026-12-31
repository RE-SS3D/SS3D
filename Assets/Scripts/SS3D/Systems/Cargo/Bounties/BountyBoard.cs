using System;
using System.Collections.Generic;
using UnityEngine;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>
    /// Who has which bounty this round, and the station's list (cargo.md §7a; /tg/ <c>bounty_machinery.dm</c>,
    /// <c>generate_bounty_list</c>). Plain C# so the rules are EditMode-testable; <see cref="BountySubSystem"/> has one a round.
    /// </summary>
    public sealed class BountyBoard
    {
        /// <summary>/tg/ <c>bounty_rolls</c>: how many there are to pick from.</summary>
        public const int ChoiceCount = 3;

        /// <summary>/tg/ <c>CIV_BOUNTY_BASELINE</c>: how many the station's list starts at.</summary>
        public const int Baseline = 5;

        /// <summary>/tg/ <c>bounty_timer</c>, before the pad's parts take some off.</summary>
        public const int ReplaceSeconds = 300;

        private const int HighPriorityPercent = 20;
        private const int PlayersPerExtra = 8;
        private const int MaxExtra = 5;
        private const int DonePerExtra = 3;
        private const int Attempts = 20;

        /// <summary>The last tries for a choice fall back on the assistant's list.</summary>
        private const int AssistantAttempts = 5;

        /// <summary>A shorter walk isn't worth handing out.</summary>
        private const int ShortestPatrol = 20;

        private const string PriorityNote = "This bounty is marked as high priority, and will reward 1.5x the normal payout!";

        private readonly BountyCatalog _catalog;
        private readonly System.Random _dice;
        private readonly Func<string, (ushort Index, string Name)> _findReagent;
        private readonly Func<IReadOnlyList<PatrolArea>> _patrols;
        private readonly Predicate<BountyRow> _isAboard;
        private readonly Dictionary<uint, Personal> _personal = new();
        private readonly List<Bounty> _station = new();

        /// <param name="findReagent">A chemical by its id; no name for one the game doesn't have.</param>
        /// <param name="patrols">The parts of the station worth a patrol.</param>
        /// <param name="isAboard">Whether the station has the goods nobody can make or buy.</param>
        public BountyBoard(BountyCatalog catalog, System.Random dice, Func<string, (ushort Index, string Name)> findReagent,
            Func<IReadOnlyList<PatrolArea>> patrols, Predicate<BountyRow> isAboard)
        {
            _catalog = catalog;
            _dice = dice;
            _findReagent = findReagent;
            _patrols = patrols;
            _isAboard = isAboard;
        }

        /// <summary>The bounties anybody can work on, high priority first.</summary>
        public IReadOnlyList<Bounty> Station => _station;

        /// <summary>Station bounties done this round (/tg/ <c>civ_bounty_tracker</c>).</summary>
        public int Served { get; private set; }

        /// <summary>Everybody on a bounty of their own.</summary>
        public IEnumerable<KeyValuePair<uint, Bounty>> Working
        {
            get
            {
                foreach (KeyValuePair<uint, Personal> personal in _personal)
                {
                    if (personal.Value.Current != null)
                    {
                        yield return new KeyValuePair<uint, Bounty>(personal.Key, personal.Value.Current);
                    }
                }
            }
        }

        /// <summary>How long the station's list is with this many aboard, the first time.</summary>
        public static int FirstLength(int players) => Baseline + Math.Clamp(players / PlayersPerExtra, 0, MaxExtra);

        /// <summary>The bounty of the crew record <paramref name="holder"/>; null without one.</summary>
        public Bounty CurrentOf(uint holder) => _personal.TryGetValue(holder, out Personal personal) ? personal.Current : null;

        /// <summary>What <paramref name="holder"/> has yet to pick from; empty when there is nothing to pick.</summary>
        public IReadOnlyList<Bounty> ChoicesOf(uint holder) =>
            _personal.TryGetValue(holder, out Personal personal) ? personal.Choices : Array.Empty<Bounty>();

        /// <summary>Seconds until <paramref name="holder"/> may ask for others; 0 when they may now.</summary>
        public int WaitOf(uint holder, int now) =>
            _personal.TryGetValue(holder, out Personal personal) && (personal.Current != null || personal.Choices.Count > 0)
                ? Math.Max(0, personal.AgainAtSeconds - now)
                : 0;

        /// <summary>Draws new bounties for <paramref name="holder"/> to pick from. False while they have to wait.</summary>
        public bool TryOffer(uint holder, string job, int now, int sooner)
        {
            if (WaitOf(holder, now) > 0)
            {
                return false;
            }

            if (!_personal.TryGetValue(holder, out Personal personal))
            {
                _personal.Add(holder, personal = new Personal());
            }

            personal.AgainAtSeconds = now + Math.Max(0, ReplaceSeconds - sooner);
            personal.Choices.Clear();
            Add(personal.Choices, Draw(BountyList.Assistant, personal.Choices));
            BountyList? own = _catalog.ListOf(job);
            for (int left = Attempts; left > 0 && personal.Choices.Count < ChoiceCount; left--)
            {
                Add(personal.Choices, Draw(left <= AssistantAttempts ? BountyList.Assistant : own ?? AnyList(), personal.Choices));
            }

            return true;
        }

        /// <summary>Takes the choice at <paramref name="index"/>, in place of any bounty <paramref name="holder"/> had.</summary>
        public bool TryPick(uint holder, int index)
        {
            if (!_personal.TryGetValue(holder, out Personal personal) || index < 0 || index >= personal.Choices.Count)
            {
                return false;
            }

            personal.Current = personal.Choices[index];
            personal.Choices.Clear();
            return true;
        }

        /// <summary>The bounty of <paramref name="holder"/> is done with, and they may ask for another at once.</summary>
        public void Finish(uint holder)
        {
            if (_personal.TryGetValue(holder, out Personal personal))
            {
                personal.Current = null;
                personal.AgainAtSeconds = 0;
            }
        }

        /// <summary>
        /// Puts one more on the station's list, of a kind that isn't in <paramref name="drawn"/> yet, and adds it there; once
        /// every kind had its turn, they start over. False when there is nothing left to ask for.
        /// </summary>
        public bool TryAddToStation(ISet<BountyList> drawn, bool mayBePriority)
        {
            if (TryAddNew(drawn, mayBePriority))
            {
                return true;
            }

            drawn.Clear();
            return TryAddNew(drawn, mayBePriority);
        }

        private bool TryAddNew(ISet<BountyList> drawn, bool mayBePriority)
        {
            List<BountyList> left = Lists();
            left.RemoveAll(drawn.Contains);
            while (left.Count > 0)
            {
                BountyList list = left[_dice.Next(left.Count)];
                left.Remove(list);
                drawn.Add(list);
                Bounty bounty = Draw(list, _station, forStation: true);
                if (bounty == null)
                {
                    continue;
                }

                if (mayBePriority && _dice.Next(100) < HighPriorityPercent)
                {
                    bounty = Prioritised(bounty);
                    _station.Insert(0, bounty);
                }
                else
                {
                    _station.Add(bounty);
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// Takes the finished ones off the station's list, and tops it up to five and one more for every three done. Those
        /// who helped with one and had the same for themselves are done with theirs: they are added to <paramref name="alsoDone"/>.
        /// </summary>
        public List<Bounty> FinishStation(ICollection<(uint Holder, string Name)> alsoDone)
        {
            List<Bounty> done = _station.FindAll(bounty => bounty.IsDone);
            foreach (Bounty bounty in done)
            {
                Served++;
                _station.Remove(bounty);
                foreach (uint helper in bounty.Contributions.Keys)
                {
                    if (CurrentOf(helper) is { } own && own.Row == bounty.Row)
                    {
                        Finish(helper);
                        alsoDone.Add((helper, own.Name));
                    }
                }
            }

            HashSet<BountyList> drawn = new();
            while (_station.Count < Baseline + (Served / DonePerExtra) && TryAddToStation(drawn, mayBePriority: false))
            {
            }

            return done;
        }

        private static Bounty Prioritised(Bounty bounty)
        {
            return new Bounty(bounty.Row, bounty.Name, bounty.Description + "\n" + PriorityNote, bounty.Reward, bounty.Required)
            {
                Reagent = bounty.Reagent,
                HighPriority = true,
            };
        }

        /// <summary>The same bounty isn't offered twice, except patrols, which are of different places.</summary>
        private static void Add(List<Bounty> choices, Bounty bounty)
        {
            if (bounty != null && !choices.Exists(has => has.Row == bounty.Row
                && (bounty.Patrol == null || has.Patrol.Area == bounty.Patrol.Area)))
            {
                choices.Add(bounty);
            }
        }

        private List<BountyList> Lists()
        {
            List<BountyList> lists = new();
            foreach (BountyRow row in _catalog.Rows)
            {
                if (!lists.Contains(row.List))
                {
                    lists.Add(row.List);
                }
            }

            return lists;
        }

        private BountyList AnyList()
        {
            List<BountyList> lists = Lists();
            return lists[_dice.Next(lists.Count)];
        }

        /// <summary>One of a list that isn't in <paramref name="taken"/>, by weight. Null when what came up can't be done here, such as a patrol of nothing.</summary>
        private Bounty Draw(BountyList list, List<Bounty> taken, bool forStation = false)
        {
            // Nobody patrols for the whole station, and what nobody can get isn't asked for. There may be two patrols, of two places.
            List<BountyRow> rows = new();
            int weight = 0;
            foreach (BountyRow row in _catalog.Rows)
            {
                if (row.List == list && (row.Kind == BountyKind.Patrol ? !forStation : !taken.Exists(has => has.Row == row))
                    && (!row.FoundOnly || _isAboard(row)))
                {
                    rows.Add(row);
                    weight += row.Weight;
                }
            }

            if (rows.Count == 0)
            {
                return null;
            }

            int at = _dice.Next(weight);
            foreach (BountyRow row in rows)
            {
                at -= row.Weight;
                if (at < 0)
                {
                    return row.Kind == BountyKind.Patrol ? MakePatrol(row) : Make(row);
                }
            }

            return null;
        }

        private Bounty Make(BountyRow row)
        {
            ushort reagent = ReagentRegistry.None;
            string subject = string.Empty;
            if (row.Kind == BountyKind.Reagent)
            {
                (reagent, subject) = _findReagent(row.Reagents[_dice.Next(row.Reagents.Count)]);
                if (string.IsNullOrEmpty(subject))
                {
                    return null;
                }
            }

            int count = row.CountUpTo > row.Count ? _dice.Next(row.Count, row.CountUpTo + 1) : row.Count;
            int reward = row.Reward + (_dice.Next(row.RewardSteps + 1) * row.RewardStep);
            return new Bounty(row, string.Format(row.Name, subject), string.Format(row.Description, subject), reward, count)
            {
                Reagent = reagent,
            };
        }

        /// <summary>Between two fifths and four fifths of an area's floor, paid by how far that is.</summary>
        private Bounty MakePatrol(BountyRow row)
        {
            IReadOnlyList<PatrolArea> areas = _patrols();
            if (areas.Count == 0)
            {
                return null;
            }

            PatrolArea area = areas[_dice.Next(areas.Count)];
            int metres = Mathf.RoundToInt(area.Tiles * _dice.Next(4, 9) * 0.1f);
            if (metres < ShortestPatrol)
            {
                return null;
            }

            return new Bounty(row, string.Format(row.Name, area.Name), string.Format(row.Description, area.Name, metres),
                Mathf.RoundToInt(row.Reward * metres / 100f), metres)
            {
                Patrol = new PatrolWalk(area.Id, metres),
            };
        }

        private sealed class Personal
        {
            public readonly List<Bounty> Choices = new();
            public Bounty Current;
            public int AgainAtSeconds;
        }
    }

    /// <summary>A part of the station that can be patrolled.</summary>
    public readonly struct PatrolArea
    {
        public readonly ushort Id;
        public readonly string Name;

        /// <summary>Floor tiles to walk on.</summary>
        public readonly int Tiles;

        public PatrolArea(ushort id, string name, int tiles)
        {
            Id = id;
            Name = name;
            Tiles = tiles;
        }
    }
}
