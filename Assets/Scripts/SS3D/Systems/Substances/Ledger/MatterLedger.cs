using System;
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>What one applied transfer moved, for the journal and the audit: heat alone has no reagent.</summary>
    public readonly struct MatterRecord
    {
        public readonly MatterSite From;
        public readonly MatterSite To;
        public readonly ushort Reagent;
        public readonly float Moles;
        public readonly float Joules;

        public MatterRecord(MatterSite from, MatterSite to, ushort reagent, float moles, float joules)
        {
            From = from;
            To = to;
            Reagent = reagent;
            Moles = moles;
            Joules = joules;
        }

        public bool IsHeat => Reagent == MatterLedger.Heat;
    }

    /// <summary>
    /// The exchange ledger (2026-12_matter-model.md, The exchange ledger; Decisions 63–66): the one path matter and heat take
    /// between reservoirs. A system posts a transfer and reads what was granted at its next tick; the exchange stage grants
    /// every matter transfer against the stage's starting state, scaling those that draw on one (site, reagent) by what it
    /// holds over what they asked, then solves heat between pairs one after another. <see cref="TransferNow"/> applies one at
    /// once for a player's action, through the same code. External accounts never limit and keep a running balance a mole
    /// and a joule at a time, so conservation is checked per reagent and per account.
    /// </summary>
    public sealed class MatterLedger
    {
        /// <summary>The reagent index a heat-only record carries.</summary>
        public const ushort Heat = ReagentRegistry.None;

        /// <summary>The coldest a requested heat transfer leaves its source (Decision 64).</summary>
        public const float ColdestKelvin = 2.7f;

        private readonly IMatterReservoirs[] _reservoirs = new IMatterReservoirs[(int)MatterSiteKind.External + 1];
        private readonly int _reagentCount;
        private readonly double[] _accountMoles;
        private readonly double[] _converted;
        private readonly double[] _accountJoules = new double[MatterSite.AccountCount];

        private readonly List<Entry> _pending = new();
        private readonly List<float> _granted = new();
        private readonly List<int> _order = new();
        private readonly List<float> _groupScale = new();
        private readonly List<MatterRecord> _journal = new();
        private readonly List<int> _siteIndices = new();
        private readonly Comparison<int> _byGroup;

        public MatterLedger(int reagentCount)
        {
            _reagentCount = Mathf.Max(1, reagentCount);
            _accountMoles = new double[MatterSite.AccountCount * _reagentCount];
            _converted = new double[_reagentCount];
            _byGroup = CompareGroups;
        }

        private enum EntryType : byte
        {
            Matter,
            HeatLink,
            HeatRequest,
        }

        /// <summary>How many transfers wait for the next exchange.</summary>
        public int PendingCount => _pending.Count;

        /// <summary>Every transfer applied since the last exchange began: that exchange's and every <see cref="TransferNow"/> since.</summary>
        public IReadOnlyList<MatterRecord> Journal => _journal;

        /// <summary>Binds the reservoirs of one kind; null unbinds them (their transfers are refused).</summary>
        public void Bind(MatterSiteKind kind, IMatterReservoirs reservoirs)
        {
            if (kind == MatterSiteKind.None || kind == MatterSiteKind.External)
            {
                throw new ArgumentException($"{kind} has no reservoirs to bind.", nameof(kind));
            }

            MatterAudit.Joined(this, _reservoirs[(int)kind], -1);
            _reservoirs[(int)kind] = reservoirs;
            MatterAudit.Joined(this, reservoirs, 1);
        }

        /// <summary>
        /// The holder reservoirs of <paramref name="kind"/> (canisters, tanks: sites that keep their own stock), made and bound
        /// on first use; a holder registers with them before it moves anything.
        /// </summary>
        public MatterHolderReservoirs Holders(MatterSiteKind kind)
        {
            if (kind == MatterSiteKind.None || kind == MatterSiteKind.External)
            {
                throw new ArgumentException($"{kind} has no reservoirs to bind.", nameof(kind));
            }

            if (_reservoirs[(int)kind] is MatterHolderReservoirs holders)
            {
                return holders;
            }

            if (_reservoirs[(int)kind] != null)
            {
                throw new InvalidOperationException($"{kind} is bound to reservoirs that are not holders.");
            }

            holders = new MatterHolderReservoirs();
            _reservoirs[(int)kind] = holders;
            return holders;
        }

        /// <summary>Unbinds <paramref name="reservoirs"/> wherever it is bound, leaving another binding alone.</summary>
        public void Unbind(IMatterReservoirs reservoirs)
        {
            for (int kind = 0; kind < _reservoirs.Length; kind++)
            {
                if (ReferenceEquals(_reservoirs[kind], reservoirs))
                {
                    MatterAudit.Joined(this, reservoirs, -1);
                    _reservoirs[kind] = null;
                }
            }
        }

        /// <summary>
        /// Posts a matter transfer for the next exchange and returns its ticket; <see cref="Granted"/> reads the moles it
        /// moved once that exchange has run. With <paramref name="kelvin"/> above 0 the moles arrive at that temperature and the
        /// joules between what they carried and what they bring are booked to <paramref name="remainder"/>; from an External
        /// account with no kelvin they arrive at the sink's own temperature.
        /// </summary>
        public int Post(MatterSite from, MatterSite to, ushort reagent, float moles, float kelvin = 0f,
            MatterAccount remainder = MatterAccount.Structure)
        {
            _pending.Add(new Entry
            {
                Type = EntryType.Matter,
                From = from,
                To = to,
                Reagent = reagent,
                Amount = moles,
                Kelvin = kelvin,
                Remainder = remainder,
            });
            return _pending.Count - 1;
        }

        /// <summary>
        /// Posts heat between two sites for the next exchange, solved exactly for two bodies over <paramref name="seconds"/>
        /// at <paramref name="conductance"/> W/K, or settled to their shared temperature when <paramref name="settle"/>.
        /// <see cref="Granted"/> reads the joules that went from <paramref name="a"/> to <paramref name="b"/>.
        /// </summary>
        public int PostHeatLink(MatterSite a, MatterSite b, float conductance, float seconds, bool settle = false)
        {
            _pending.Add(new Entry
            {
                Type = EntryType.HeatLink,
                From = a,
                To = b,
                Reagent = Heat,
                Amount = conductance,
                Seconds = seconds,
                Settle = settle,
            });
            return _pending.Count - 1;
        }

        /// <summary>Posts <paramref name="joules"/> of heat from one site to another, stopping the source at <see cref="ColdestKelvin"/>.</summary>
        public int PostHeat(MatterSite from, MatterSite to, float joules)
        {
            _pending.Add(new Entry
            {
                Type = EntryType.HeatRequest,
                From = from,
                To = to,
                Reagent = Heat,
                Amount = joules,
            });
            return _pending.Count - 1;
        }

        /// <summary>What the transfer with <paramref name="ticket"/> moved at the last exchange: moles, or joules for heat; 0 when refused.</summary>
        public float Granted(int ticket) => ticket >= 0 && ticket < _granted.Count ? _granted[ticket] : 0f;

        /// <summary>
        /// Applies one matter transfer at once, on the main thread, as the exchange would (Decision 65): a pour, a drink, a
        /// bleed. Returns the moles moved: what was asked, or what the source held, or 0 when the sink refuses.
        /// </summary>
        public float TransferNow(MatterSite from, MatterSite to, ushort reagent, float moles, float kelvin = 0f,
            MatterAccount remainder = MatterAccount.Structure)
        {
            if (!CanMove(from, to, reagent) || moles <= 0f)
            {
                return 0f;
            }

            float available = AvailableAt(from, reagent);
            return Apply(from, to, reagent, Mathf.Min(moles, available), kelvin, remainder);
        }

        /// <summary>Moves <paramref name="joules"/> of heat at once, stopping the source at <see cref="ColdestKelvin"/>; returns what moved.</summary>
        public float HeatNow(MatterSite from, MatterSite to, float joules) => ApplyHeat(from, to, joules);

        /// <summary>Joules every recipe has released, less what they took in.</summary>
        public double ReactedJoules { get; private set; }

        /// <summary>
        /// Runs up to <paramref name="batches"/> of a recipe at <paramref name="site"/> at once and returns how many ran: its
        /// scarcest ingredient limits it. A floor reacts with the <paramref name="air"/> over it (Decision 96): an ingredient
        /// comes from the site if it lies there, else from the air; a product goes to the air if it takes it, else to the site;
        /// the energy goes to the air, and what heat the ingredients held past their products' goes to the fire account. With
        /// no air (<c>default</c>) the site keeps it all: a pipe, a canister, a tank.
        /// </summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidLedgerLosses", "SS3D.Systems.Substances.GasReactionStage")]
        public float React(MatterSite site, MatterSite air, RecipeRow row, float batches)
        {
            if (ReservoirsOf(site) == null || (!air.IsNone && ReservoirsOf(air) == null))
            {
                return 0f;
            }

            bool isOpen = !air.IsNone;
            for (int i = 0; i < row.Ingredients.Count; i++)
            {
                RecipeRow.Part part = row.Ingredients[i];
                batches = Mathf.Min(batches, AvailableAt(SourceOf(site, air, part.Reagent), part.Reagent) / part.Moles);
            }

            for (int i = 0; isOpen && i < row.Results.Count; i++)
            {
                ushort product = row.Results[i].Reagent;
                if (!ReservoirsOf(air).Accepts(air.Index, product) && !ReservoirsOf(site).Accepts(site.Index, product))
                {
                    return 0f;
                }
            }

            if (!(batches > 0f))
            {
                return 0f;
            }

            MatterSite heated = isOpen ? air : site;
            float kelvin = SinkKelvin(heated);
            float carried = 0f;
            for (int i = 0; i < row.Ingredients.Count; i++)
            {
                RecipeRow.Part part = row.Ingredients[i];
                MatterSite from = SourceOf(site, air, part.Reagent);
                carried += ReservoirsOf(from).Take(from.Index, part.Reagent, batches * part.Moles);
            }

            for (int i = 0; i < row.Results.Count; i++)
            {
                RecipeRow.Part part = row.Results[i];
                MatterSite to = isOpen && !ReservoirsOf(air).Accepts(air.Index, part.Reagent) ? site : heated;
                float joules = ReservoirsOf(to).HeatOf(to.Index, part.Reagent, batches * part.Moles, kelvin);
                ReservoirsOf(to).Put(to.Index, part.Reagent, batches * part.Moles, joules);
                carried -= joules;
            }

            float released = batches * row.JoulesPerBatch;
            if (isOpen)
            {
                Book(MatterAccount.Fire, Heat, 0f, carried);
            }
            else
            {
                released += carried;
            }

            ReservoirsOf(heated).AddHeat(heated.Index, released);
            BookConversion(row, batches);
            return batches;
        }

        // Where a floor reaction finds a reagent: on the tile, else in its air.
        private MatterSite SourceOf(MatterSite site, MatterSite air, ushort reagent) =>
            air.IsNone || AvailableAt(site, reagent) > 0f ? site : air;

        /// <summary>
        /// Books <paramref name="batches"/> of a recipe that a reservoir ran on its own contents (a container's mix, the cells'
        /// fire). The moles come from the recipe, not from what the caller did, so one that converts anything else fails the
        /// audit (Decision 98).
        /// </summary>
        [SingleWriter("SS3D.Systems.Substances.SubstanceContainer", "SS3D.Systems.Atmospherics.AtmosLedgerSite")]
        public void Converted(RecipeRow row, float batches) => BookConversion(row, batches);

        private void BookConversion(RecipeRow row, float batches)
        {
            ReactedJoules += (double)batches * row.JoulesPerBatch;
            for (int i = 0; i < row.Ingredients.Count; i++)
            {
                _converted[row.Ingredients[i].Reagent] -= (double)batches * row.Ingredients[i].Moles;
            }

            for (int i = 0; i < row.Results.Count; i++)
            {
                _converted[row.Results[i].Reagent] += (double)batches * row.Results[i].Moles;
            }
        }

        /// <summary>
        /// Books matter or heat that already left the cells for <paramref name="account"/>, or came from it when negative: what
        /// atmos's jobs vent and what a wall or floor change empties (Decision 99). Nothing else moves beside the ledger.
        /// </summary>
        [SingleWriter("SS3D.Systems.Atmospherics.AtmosLedgerSite")]
        public void BookLoss(MatterAccount account, ushort reagent, double moles, double joules)
        {
            if (reagent < _reagentCount)
            {
                _accountMoles[(int)account * _reagentCount + reagent] += moles;
            }

            _accountJoules[(int)account] += joules;
        }

        /// <summary>
        /// The exchange stage (Decision 64): matter against the stage's starting state, scaled where a (site, reagent) is short,
        /// in a stable (site, reagent) order; then heat, one pair after another against each pair's current state.
        /// </summary>
        public void Exchange()
        {
            _journal.Clear();
            _granted.Clear();
            for (int i = 0; i < _pending.Count; i++)
            {
                _granted.Add(0f);
            }

            GrantMatter();
            for (int i = 0; i < _pending.Count; i++)
            {
                Entry entry = _pending[i];
                if (entry.Type == EntryType.HeatLink)
                {
                    _granted[i] = SolveLink(entry);
                }
                else if (entry.Type == EntryType.HeatRequest)
                {
                    _granted[i] = ApplyHeat(entry.From, entry.To, entry.Amount);
                }
            }

            _pending.Clear();
        }

        /// <summary>Every site whose gas reacts on the reactions stage (<see cref="IReactiveReservoirs"/>), replacing what <paramref name="sites"/> held.</summary>
        public void CopyReactiveSites(List<MatterSite> sites)
        {
            sites.Clear();
            for (int kind = 0; kind < _reservoirs.Length; kind++)
            {
                if (_reservoirs[kind] is IReactiveReservoirs reactive)
                {
                    _siteIndices.Clear();
                    reactive.CopySites(_siteIndices);
                    foreach (int index in _siteIndices)
                    {
                        sites.Add(new MatterSite((MatterSiteKind)kind, index));
                    }
                }
            }
        }

        /// <summary>Registry indices the ledger books (its accounts' width).</summary>
        public int ReagentCount => _reagentCount;

        /// <summary>
        /// Moles of <paramref name="reagent"/> in every bound reservoir plus every account's balance, less what recipes made of
        /// it: what no move through the ledger and no booked recipe changes (<see cref="MatterAudit"/>).
        /// </summary>
        public double Census(ushort reagent) => Census(reagent, out _);

        /// <inheritdoc cref="Census(ushort)"/>
        /// <param name="stock">The sum of every reservoir's and account's size, for a tolerance that scales with them.</param>
        public double Census(ushort reagent, out double stock)
        {
            double total = 0d;
            stock = 0d;
            for (int kind = 0; kind < _reservoirs.Length; kind++)
            {
                double held = _reservoirs[kind]?.Total(reagent) ?? 0d;
                total += held;
                stock += Math.Abs(held);
            }

            for (int account = 0; account < MatterSite.AccountCount; account++)
            {
                double balance = AccountMoles((MatterAccount)account, reagent);
                total += balance;
                stock += Math.Abs(balance);
            }

            return reagent < _reagentCount ? total - _converted[reagent] : total;
        }

        /// <summary>Net moles of <paramref name="reagent"/> booked into <paramref name="account"/> (what left the reservoirs for it).</summary>
        public double AccountMoles(MatterAccount account, ushort reagent) =>
            reagent < _reagentCount ? _accountMoles[(int)account * _reagentCount + reagent] : 0d;

        /// <summary>Net joules booked into <paramref name="account"/>.</summary>
        public double AccountJoules(MatterAccount account) => _accountJoules[(int)account];

        /// <summary>The site's temperature and heat capacity, through its reservoirs; false where unbound or empty.</summary>
        public bool TryGetHeat(MatterSite site, out float kelvin, out float capacity)
        {
            IMatterReservoirs reservoirs = ReservoirsOf(site);
            if (reservoirs == null)
            {
                kelvin = 0f;
                capacity = 0f;
                return false;
            }

            return reservoirs.TryGetHeat(site.Index, out kelvin, out capacity);
        }

        /// <summary>Moles of <paramref name="reagent"/> the site holds; External accounts hold without limit.</summary>
        public float AvailableAt(MatterSite site, ushort reagent)
        {
            if (site.IsExternal)
            {
                return float.PositiveInfinity;
            }

            IMatterReservoirs reservoirs = ReservoirsOf(site);
            return reservoirs != null ? Mathf.Max(0f, reservoirs.Available(site.Index, reagent)) : 0f;
        }

        private void GrantMatter()
        {
            _order.Clear();
            for (int i = 0; i < _pending.Count; i++)
            {
                Entry entry = _pending[i];
                if (entry.Type == EntryType.Matter && entry.Amount > 0f && CanMove(entry.From, entry.To, entry.Reagent))
                {
                    _order.Add(i);
                }
            }

            _order.Sort(_byGroup);

            // Every group's scale from the stage's starting state, before anything moves.
            _groupScale.Clear();
            for (int start = 0; start < _order.Count;)
            {
                Entry first = _pending[_order[start]];
                int end = start;
                float requested = 0f;
                while (end < _order.Count && SameGroup(_pending[_order[end]], first))
                {
                    requested += _pending[_order[end]].Amount;
                    end++;
                }

                float available = AvailableAt(first.From, first.Reagent);
                float scale = requested > available ? available / requested : 1f;
                for (int i = start; i < end; i++)
                {
                    _groupScale.Add(scale);
                }

                start = end;
            }

            for (int i = 0; i < _order.Count; i++)
            {
                int ticket = _order[i];
                Entry entry = _pending[ticket];
                _granted[ticket] = Apply(entry.From, entry.To, entry.Reagent, entry.Amount * _groupScale[i], entry.Kelvin, entry.Remainder);
            }
        }

        private float Apply(MatterSite from, MatterSite to, ushort reagent, float moles, float kelvin, MatterAccount remainder)
        {
            if (moles <= 0f)
            {
                return 0f;
            }

            IMatterReservoirs source = ReservoirsOf(from);
            IMatterReservoirs sink = ReservoirsOf(to);
            float carried;
            if (from.IsExternal)
            {
                float arriveAt = kelvin > 0f ? kelvin : SinkKelvin(to);
                carried = sink != null ? sink.HeatOf(to.Index, reagent, moles, arriveAt) : 0f;
                Book(from.Account, reagent, -moles, -carried);
            }
            else
            {
                moles = Mathf.Min(moles, Mathf.Max(0f, source.Available(from.Index, reagent)));
                if (moles <= 0f)
                {
                    return 0f;
                }

                carried = source.Take(from.Index, reagent, moles);
            }

            float arriving = carried;
            if (kelvin > 0f && !from.IsExternal && sink != null)
            {
                arriving = sink.HeatOf(to.Index, reagent, moles, kelvin);
                Book(remainder, Heat, 0f, carried - arriving);
                _journal.Add(new MatterRecord(from, MatterSite.External(remainder), Heat, 0f, carried - arriving));
            }

            if (to.IsExternal)
            {
                Book(to.Account, reagent, moles, arriving);
            }
            else
            {
                sink.Put(to.Index, reagent, moles, arriving);
            }

            _journal.Add(new MatterRecord(from, to, reagent, moles, arriving));
            return moles;
        }

        private float SolveLink(Entry link)
        {
            if (!TryGetHeat(link.From, out float kelvinA, out float capacityA)
                || !TryGetHeat(link.To, out float kelvinB, out float capacityB))
            {
                return 0f;
            }

            float joules = link.Settle
                ? ContainerHeat.SettleJoules(kelvinA, capacityA, kelvinB, capacityB)
                : ContainerHeat.ExchangeJoules(kelvinA, capacityA, kelvinB, capacityB, link.Amount, link.Seconds);
            if (joules == 0f)
            {
                return 0f;
            }

            ReservoirsOf(link.From).AddHeat(link.From.Index, -joules);
            ReservoirsOf(link.To).AddHeat(link.To.Index, joules);
            _journal.Add(new MatterRecord(link.From, link.To, Heat, 0f, joules));
            return joules;
        }

        private float ApplyHeat(MatterSite from, MatterSite to, float joules)
        {
            if (joules <= 0f || from.Equals(to))
            {
                return 0f;
            }

            if (!from.IsExternal)
            {
                if (!TryGetHeat(from, out float kelvin, out float capacity))
                {
                    return 0f;
                }

                joules = Mathf.Min(joules, Mathf.Max(0f, (kelvin - ColdestKelvin) * capacity));
            }

            if (joules <= 0f || (!to.IsExternal && !TryGetHeat(to, out _, out _)))
            {
                return 0f;
            }

            if (from.IsExternal)
            {
                Book(from.Account, Heat, 0f, -joules);
            }
            else
            {
                ReservoirsOf(from).AddHeat(from.Index, -joules);
            }

            if (to.IsExternal)
            {
                Book(to.Account, Heat, 0f, joules);
            }
            else
            {
                ReservoirsOf(to).AddHeat(to.Index, joules);
            }

            _journal.Add(new MatterRecord(from, to, Heat, 0f, joules));
            return joules;
        }

        private bool CanMove(MatterSite from, MatterSite to, ushort reagent)
        {
            if (from.IsNone || to.IsNone || from.Equals(to) || reagent >= _reagentCount || (from.IsExternal && to.IsExternal))
            {
                return false;
            }

            if (!from.IsExternal && ReservoirsOf(from) == null)
            {
                return false;
            }

            if (to.IsExternal)
            {
                return true;
            }

            IMatterReservoirs sink = ReservoirsOf(to);
            return sink != null && sink.Accepts(to.Index, reagent);
        }

        private float SinkKelvin(MatterSite to) =>
            TryGetHeat(to, out float kelvin, out _) && kelvin > 0f ? kelvin : SubstanceConstants.DefaultAmbientKelvin;

        private IMatterReservoirs ReservoirsOf(MatterSite site) =>
            site.IsExternal || site.IsNone ? null : _reservoirs[(int)site.Kind];

        private void Book(MatterAccount account, ushort reagent, float moles, float joules)
        {
            if (reagent < _reagentCount)
            {
                _accountMoles[(int)account * _reagentCount + reagent] += moles;
            }

            _accountJoules[(int)account] += joules;
        }

        private int CompareGroups(int a, int b)
        {
            Entry x = _pending[a];
            Entry y = _pending[b];
            int byFrom = x.From.Key.CompareTo(y.From.Key);
            if (byFrom != 0)
            {
                return byFrom;
            }

            int byReagent = x.Reagent.CompareTo(y.Reagent);
            return byReagent != 0 ? byReagent : a.CompareTo(b);
        }

        private static bool SameGroup(Entry a, Entry b) => a.From.Equals(b.From) && a.Reagent == b.Reagent;

        private struct Entry
        {
            public EntryType Type;
            public MatterSite From;
            public MatterSite To;
            public ushort Reagent;
            public float Amount;
            public float Seconds;
            public float Kelvin;
            public MatterAccount Remainder;
            public bool Settle;
        }
    }
}
