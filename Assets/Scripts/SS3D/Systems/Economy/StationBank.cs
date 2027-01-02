using System;
using System.Collections.Generic;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Economy
{
    /// <summary>What one account got out of a payout: the paycheck, or nothing because the budget couldn't cover it.</summary>
    public readonly struct PaydayResult
    {
        public readonly BankAccount Account;
        public readonly bool Paid;

        public PaydayResult(BankAccount account, bool paid)
        {
            Account = account;
            Paid = paid;
        }
    }

    /// <summary>
    /// The station's money: seven department budgets and the crew's accounts (economy.md §2–§4). Plain C# so the
    /// rules are EditMode-testable; <see cref="EconomySubSystem"/> holds the server's one and replicates it.
    /// </summary>
    public sealed class StationBank
    {
        private readonly Dictionary<Department, DepartmentBudget> _budgets = new();
        private readonly Dictionary<CrewRecordId, BankAccount> _accounts = new();

        /// <summary>Accounts in the order they opened, so a payout that runs short pays the earliest first.</summary>
        private readonly List<BankAccount> _ledger = new();

        private readonly HashSet<int> _numbers = new();
        private readonly Random _random;

        public StationBank(Random random)
        {
            _random = random;
            foreach (Department department in new[]
                     {
                         Department.Civilian, Department.Engineering, Department.Science, Department.Medical,
                         Department.Service, Department.Security, Department.Cargo,
                     })
            {
                DepartmentBudget budget = new(department, StartingBalance(department));
                budget.Changed += changed => BudgetChanged?.Invoke(changed);
                _budgets.Add(department, budget);
            }
        }

        public event Action<DepartmentBudget> BudgetChanged;

        public event Action<BankAccount> AccountChanged;

        public IReadOnlyCollection<DepartmentBudget> Budgets => _budgets.Values;

        public IReadOnlyList<BankAccount> Accounts => _ledger;

        /// <summary>The department's budget; null for Command and for no department, which have none.</summary>
        public DepartmentBudget BudgetOf(Department department) => _budgets.GetValueOrDefault(department);

        public bool TryGetAccount(CrewRecordId holder, out BankAccount account) => _accounts.TryGetValue(holder, out account);

        /// <summary>
        /// Opens an account with its starting money. Null when there is nobody to hold it or no department to pay
        /// it, which is how someone without a job (a Nuclear Operative) ends up with none.
        /// </summary>
        public BankAccount Open(CrewRecordId holder, string holderName, Department payDepartment, PayGrade grade)
        {
            if (holder.IsNone || BudgetOf(payDepartment) == null || _accounts.ContainsKey(holder))
            {
                return null;
            }

            BankAccount account = new(NextNumber(), holder, holderName, payDepartment, grade);
            _accounts.Add(holder, account);
            _ledger.Add(account);
            account.Move(EconomyRules.StartingMoney(grade), "Shift payment");
            AccountChanged?.Invoke(account);
            return account;
        }

        /// <summary>A new job changes the grade and the paying department from the next payday (§8).</summary>
        public void ChangeJob(CrewRecordId holder, Department payDepartment, PayGrade grade)
        {
            if (!_accounts.TryGetValue(holder, out BankAccount account) || BudgetOf(payDepartment) == null)
            {
                return;
            }

            account.ChangeJob(payDepartment, grade);
            AccountChanged?.Invoke(account);
        }

        /// <summary>
        /// The five-minute payout: every budget receives the grant, then every account one paycheck out of its
        /// department's (grants first, as on /tg/). Each budget's payroll is one line. A budget that can't cover a
        /// paycheck pays nothing for it, and the pay isn't owed later.
        /// </summary>
        public List<PaydayResult> PayOut(int roundSeconds)
        {
            foreach (DepartmentBudget budget in _budgets.Values)
            {
                budget.Post(roundSeconds, BudgetLineKind.Grant, "Station grant", EconomyRules.Grant);
            }

            List<PaydayResult> results = new(_ledger.Count);
            Dictionary<Department, (int Count, int Total)> payroll = new();
            foreach (BankAccount account in _ledger)
            {
                Department department = account.PayDepartment;
                payroll.TryGetValue(department, out (int Count, int Total) run);
                int pay = EconomyRules.Payday(account.Grade);
                bool paid = run.Total + pay <= _budgets[department].Balance;
                if (paid)
                {
                    payroll[department] = (run.Count + 1, run.Total + pay);
                    account.Move(pay, "Payday");
                }

                results.Add(new PaydayResult(account, paid));
            }

            foreach (KeyValuePair<Department, (int Count, int Total)> run in payroll)
            {
                _budgets[run.Key].Post(roundSeconds, BudgetLineKind.Payroll, $"Payroll: {run.Value.Count} crew", -run.Value.Total);
            }

            foreach (PaydayResult result in results)
            {
                if (result.Paid)
                {
                    AccountChanged?.Invoke(result.Account);
                }
            }

            return results;
        }

        /// <summary>
        /// Takes <paramref name="price"/> from the holder's account and puts it in <paramref name="earner"/>'s budget.
        /// False, moving nothing, without an account or with too little in it.
        /// </summary>
        public bool TrySpend(CrewRecordId holder, int price, Department earner, string what, int roundSeconds)
        {
            if (!TryPay(holder, price, what))
            {
                return false;
            }

            BudgetOf(earner)?.Post(roundSeconds, BudgetLineKind.Sale, $"Sale: {what}", price);
            return true;
        }

        /// <summary>
        /// Takes <paramref name="price"/> from the holder's account and sends it off the station. False, moving nothing,
        /// without an account or with too little in it.
        /// </summary>
        public bool TryPay(CrewRecordId holder, int price, string what)
        {
            if (price < 0 || !_accounts.TryGetValue(holder, out BankAccount account) || account.Balance < price)
            {
                return false;
            }

            account.Move(-price, what);
            AccountChanged?.Invoke(account);
            return true;
        }

        /// <summary>Pays <paramref name="amount"/> into the holder's account from off the station. False without an account.</summary>
        public bool Credit(CrewRecordId holder, int amount, string what)
        {
            if (amount <= 0 || !_accounts.TryGetValue(holder, out BankAccount account))
            {
                return false;
            }

            account.Move(amount, what);
            AccountChanged?.Invoke(account);
            return true;
        }

        /// <summary>The account with this number, or whose holder has this name. <see cref="TransferResult.None"/> when there is exactly one.</summary>
        public TransferResult Find(string numberOrName, out BankAccount found)
        {
            found = null;
            string wanted = (numberOrName ?? string.Empty).Trim().TrimStart('#');
            bool isNumber = int.TryParse(wanted, out int number);
            foreach (BankAccount account in _ledger)
            {
                if (isNumber && account.Number == number)
                {
                    found = account;
                    return TransferResult.None;
                }

                if (wanted.Length == 0 || !string.Equals(account.HolderName, wanted, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (found != null)
                {
                    found = null;
                    return TransferResult.SharedName;
                }

                found = account;
            }

            return found != null ? TransferResult.None : TransferResult.NoSuchAccount;
        }

        /// <summary>Moves credits from one account to another. Nothing moves unless it is <see cref="TransferResult.Sent"/>.</summary>
        public TransferResult Transfer(BankAccount from, BankAccount to, int amount)
        {
            if (from == to)
            {
                return TransferResult.OwnAccount;
            }

            if (amount <= 0)
            {
                return TransferResult.BadAmount;
            }

            if (from.Balance < amount)
            {
                return TransferResult.CannotAfford;
            }

            from.Move(-amount, "To " + to.HolderName);
            to.Move(amount, "From " + from.HolderName);
            AccountChanged?.Invoke(from);
            AccountChanged?.Invoke(to);
            return TransferResult.Sent;
        }

        /// <summary>A new round: no accounts, and every budget back to what it starts with.</summary>
        public void Reset()
        {
            _accounts.Clear();
            _ledger.Clear();
            _numbers.Clear();
            foreach (DepartmentBudget budget in _budgets.Values)
            {
                budget.Reset(StartingBalance(budget.Department));
            }
        }

        private static int StartingBalance(Department department) =>
            department == Department.Cargo ? 0 : EconomyRules.BudgetAtRoundStart;

        private int NextNumber()
        {
            int number;
            do
            {
                number = _random.Next(100000, 1000000);
            }
            while (!_numbers.Add(number));

            return number;
        }
    }
}
