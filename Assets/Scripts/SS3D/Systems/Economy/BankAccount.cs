using System.Collections.Generic;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Economy
{
    /// <summary>One line of an account's history.</summary>
    public readonly struct AccountEntry
    {
        public readonly int Delta;
        public readonly string Reason;

        public AccountEntry(int delta, string reason)
        {
            Delta = delta;
            Reason = reason;
        }
    }

    /// <summary>
    /// A crew member's money (economy.md §2). It belongs to a crew record; whoever presents a card bound to that
    /// record spends it. Only <see cref="StationBank"/> moves money in it.
    /// </summary>
    public sealed class BankAccount
    {
        /// <summary>History lines kept, oldest dropped first (/tg/'s figure).</summary>
        public const int HistorySize = 20;

        private readonly List<AccountEntry> _history = new();

        internal BankAccount(int number, CrewRecordId holder, string holderName, Department payDepartment, PayGrade grade)
        {
            Number = number;
            Holder = holder;
            HolderName = holderName;
            PayDepartment = payDepartment;
            Grade = grade;
        }

        public int Number { get; }

        public CrewRecordId Holder { get; }

        public string HolderName { get; }

        /// <summary>The department whose budget pays this account, and whose vendors it buys cheaply from.</summary>
        public Department PayDepartment { get; private set; }

        public PayGrade Grade { get; private set; }

        public int Balance { get; private set; }

        public IReadOnlyList<AccountEntry> History => _history;

        internal void Move(int delta, string reason)
        {
            Balance += delta;
            if (_history.Count >= HistorySize)
            {
                _history.RemoveAt(0);
            }

            _history.Add(new AccountEntry(delta, reason));
        }

        internal void ChangeJob(Department payDepartment, PayGrade grade)
        {
            PayDepartment = payDepartment;
            Grade = grade;
        }
    }
}
