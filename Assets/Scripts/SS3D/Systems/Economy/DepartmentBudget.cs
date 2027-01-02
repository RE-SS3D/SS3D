using System;
using System.Collections.Generic;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Economy
{
    public enum BudgetLineKind : byte
    {
        Grant = 0,
        Payroll = 1,
        Sale = 2,

        /// <summary>A supply pack the department asked Cargo for.</summary>
        Purchase = 3,
    }

    /// <summary>One movement of a department budget that its bank made, with the reason (economy.md §1).</summary>
    public readonly struct BudgetLine
    {
        public readonly int Number;
        public readonly int RoundSeconds;
        public readonly BudgetLineKind Kind;
        public readonly string Text;
        public readonly int Delta;
        public readonly int BalanceAfter;

        public BudgetLine(int number, int roundSeconds, BudgetLineKind kind, string text, int delta, int balanceAfter)
        {
            Number = number;
            RoundSeconds = roundSeconds;
            Kind = kind;
            Text = text;
            Delta = delta;
            BalanceAfter = balanceAfter;
        }
    }

    /// <summary>
    /// A department's money (economy.md §3). It never goes below zero. What the bank moves is kept as lines; a
    /// caller that moves money with <see cref="Adjust"/> keeps its own record of why (the cargo ledger).
    /// </summary>
    public sealed class DepartmentBudget
    {
        /// <summary>Lines kept, oldest dropped first.</summary>
        public const int MaxLines = 64;

        private readonly List<BudgetLine> _lines = new();
        private int _nextLineNumber = 1;

        public DepartmentBudget(Department department, int balance)
        {
            Department = department;
            Balance = Math.Max(0, balance);
        }

        public event Action<DepartmentBudget> Changed;

        public Department Department { get; }

        public int Balance { get; private set; }

        public IReadOnlyList<BudgetLine> Lines => _lines;

        /// <summary>Moves <paramref name="delta"/> credits and returns what moved: a debit takes no more than there is.</summary>
        public int Adjust(int delta)
        {
            int moved = Math.Max(delta, -Balance);
            if (moved != 0)
            {
                Balance += moved;
                Changed?.Invoke(this);
            }

            return moved;
        }

        /// <summary><see cref="Adjust"/>, with a line saying why.</summary>
        public void Post(int roundSeconds, BudgetLineKind kind, string text, int delta)
        {
            int moved = Adjust(delta);
            if (_lines.Count >= MaxLines)
            {
                _lines.RemoveAt(0);
            }

            _lines.Add(new BudgetLine(_nextLineNumber++, roundSeconds, kind, text, moved, Balance));
        }

        /// <summary>A new round: <paramref name="balance"/> and no history.</summary>
        public void Reset(int balance)
        {
            _lines.Clear();
            _nextLineNumber = 1;
            Balance = Math.Max(0, balance);
            Changed?.Invoke(this);
        }
    }
}
