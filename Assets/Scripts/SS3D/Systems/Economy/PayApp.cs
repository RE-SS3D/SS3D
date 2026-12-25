using System.IO;
using SS3D.Core;
using SS3D.Systems.Computers;

namespace SS3D.Systems.Economy
{
    /// <summary>The account of the card in the device (economy.md §11; /tg/ <c>nt_pay.dm</c>): balance, history, and sending credits.</summary>
    public sealed class PayApp : ComputerApp
    {
        public const string AppId = "pay";

        /// <summary>Sends <see cref="ComputerInput.Value"/> credits to the account whose number or holder is <see cref="ComputerInput.Text"/>.</summary>
        public const byte Send = 1;

        public const int NameLength = 60;

        private EconomySubSystem _economy;
        private TransferResult _result;

        public override string Id => AppId;

        public override int MaxTextLength => NameLength;

        public override void Write(BinaryWriter data)
        {
            PayReport report = new() { Result = _result };
            if (TryGetAccount(out BankAccount account))
            {
                report.HasAccount = true;
                report.Holder = account.HolderName ?? string.Empty;
                report.Number = account.Number;
                report.Balance = account.Balance;
                for (int i = account.History.Count - 1; i >= 0; i--)
                {
                    report.History.Add((account.History[i].Delta, account.History[i].Reason ?? string.Empty));
                }
            }

            report.Write(data);
        }

        public override void Input(in ComputerInput input)
        {
            if (input.Action == Send && TryGetAccount(out BankAccount account))
            {
                _result = _economy.ServerTransfer(account, input.Text, input.Value);
                Changed();
            }
        }

        public override void OnOpened() => _result = TransferResult.None;

        protected override void OnInstalled()
        {
            if (SubSystems.TryGet(out _economy))
            {
                _economy.Bank.AccountChanged += HandleAccountChanged;
            }
        }

        protected override void OnRemoved()
        {
            if (_economy != null)
            {
                _economy.Bank.AccountChanged -= HandleAccountChanged;
            }
        }

        private bool TryGetAccount(out BankAccount account)
        {
            account = null;
            return _economy != null && Device.Card != null && _economy.Bank.TryGetAccount(Device.Card.BoundRecordId, out account);
        }

        private void HandleAccountChanged(BankAccount changed)
        {
            if (Device.Card != null && Device.Card.BoundRecordId == changed.Holder)
            {
                Changed();
            }
        }
    }
}
