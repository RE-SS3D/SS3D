using System.Collections.Generic;
using SS3D.Systems.Economy;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The lines of the ledger and the budget behind them (cargo.md §4): every credit that moves gets a line with a reason, and what
    /// the bank moves by itself, the grant and the payroll, is copied in between.
    /// </summary>
    public sealed class CargoBooks
    {
        private readonly List<CargoLedgerEntry> _entries = new();
        private DepartmentBudget _budget;

        /// <summary>The last of the budget's own lines copied into the ledger.</summary>
        private int _lastBudgetLine;

        public int Balance => _budget?.Balance ?? 0;

        public IReadOnlyList<CargoLedgerEntry> Entries => _entries;

        public bool AreOf(DepartmentBudget budget) => ReferenceEquals(budget, _budget);

        /// <summary>Starts over with this budget.</summary>
        public void Open(DepartmentBudget budget)
        {
            _budget = budget;
            _entries.Clear();
            _lastBudgetLine = 0;
        }

        public void Post(int roundSeconds, CargoLedgerKind kind, string text, int delta)
        {
            // What the bank moved first, so the lines stay in the order the money moved.
            Pull();
            int moved = _budget?.Adjust(delta) ?? 0;
            Add(roundSeconds, kind, text, moved, Balance);
        }

        /// <summary>Copies what the bank moved since the last time. Safe to call every frame.</summary>
        public void Pull()
        {
            if (_budget == null)
            {
                return;
            }

            foreach (BudgetLine line in _budget.Lines)
            {
                if (line.Number <= _lastBudgetLine)
                {
                    continue;
                }

                _lastBudgetLine = line.Number;
                CargoLedgerKind kind = line.Kind switch
                {
                    BudgetLineKind.Grant => CargoLedgerKind.Grant,
                    BudgetLineKind.Payroll => CargoLedgerKind.Payroll,
                    _ => CargoLedgerKind.Sale,
                };
                Add(line.RoundSeconds, kind, line.Text, line.Delta, line.BalanceAfter);
            }
        }

        private void Add(int roundSeconds, CargoLedgerKind kind, string text, int delta, int balanceAfter)
        {
            _entries.Add(new CargoLedgerEntry
            {
                Number = _entries.Count + 1,
                RoundSeconds = roundSeconds,
                Kind = kind,
                Text = text,
                Delta = delta,
                BalanceAfter = balanceAfter,
            });
        }
    }
}
