using SS3D.Core;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>Server: who is ordering, by the ID card they use: what it opens, whose money it spends, and who pays them.</summary>
    public readonly struct CargoCustomer
    {
        private CargoCustomer(CrewRecordId record, AccessMask access, BankAccount account)
        {
            Record = record;
            Access = access;
            Account = account;
        }

        public CrewRecordId Record { get; }

        public AccessMask Access { get; }

        /// <summary>Null without a card or for a card with no account.</summary>
        public BankAccount Account { get; }

        /// <summary>The department a request may be charged to: the one that pays them, unless that is Cargo.</summary>
        public Department Department =>
            Account != null && Account.PayDepartment != Department.Cargo ? Account.PayDepartment : Department.None;

        public static CargoCustomer Of(CrewRecordId record)
        {
            AccessMask access = SubSystems.TryGet(out IdAccessSubSystem ids) && ids.TryGetRecord(record, out CrewRecord crew)
                ? crew.Access
                : AccessMask.None;
            BankAccount account = null;
            if (SubSystems.TryGet(out EconomySubSystem economy))
            {
                economy.Bank.TryGetAccount(record, out account);
            }

            return new CargoCustomer(record, access, account);
        }

        /// <summary>Buys <paramref name="pack"/> with their own money, and tells them what it cost.</summary>
        public CargoRefusal Buy(CargoLedger ledger, SupplyPack pack, int roundSeconds, out CargoOrder order)
        {
            CargoRefusal refusal = ledger.TryBuy(pack, Record, Access, roundSeconds, out order);
            if (refusal == CargoRefusal.None)
            {
                Tell(Record, $"Cargo order #{order.Id}: {order.Price} cr have been charged to your bank account.");
            }

            return refusal;
        }

        /// <summary>Tells whoever paid for <paramref name="order"/> themselves that it has come.</summary>
        public static void TellOfArrival(CargoOrder order)
        {
            if (order.IsPrivate)
            {
                Tell(new CrewRecordId(order.OrderedByRecord), $"Cargo order #{order.Id} has shipped.");
            }
        }

        private static void Tell(CrewRecordId record, string text)
        {
            if (SubSystems.TryGet(out EconomySubSystem economy))
            {
                economy.ServerTellCarriers(record, text);
            }
        }
    }
}
