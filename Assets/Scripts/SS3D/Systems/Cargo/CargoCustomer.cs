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

        /// <summary>
        /// Whether they spend their own department's budget and decide what others ask for from any computer (/tg/
        /// <c>ACCESS_BUDGET</c>): a head of staff, or a cargo technician. /tg/'s warden does too; there is no such job here yet.
        /// </summary>
        public bool HoldsBudget => Account != null && (Access.HasAll(new AccessMask(AccessLevel.Command))
            || (Account.PayDepartment == Department.Cargo && Access.HasAll(new AccessMask(AccessLevel.Cargo))));

        /// <summary>Whether <paramref name="pack"/> is for sale to them away from the ordering console, which sells everything.</summary>
        public bool MayOrder(SupplyPack pack) => Access.HasAll(new AccessMask(pack.BuyAccess));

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

        /// <summary>Tells everybody who pays for an order themselves what became of it as the shuttle left CentCom.</summary>
        public static void TellOf(CargoDispatch dispatch)
        {
            foreach (CargoOrder order in dispatch.Feed)
            {
                Tell(order, $"Goody order size exceeds free shipping limit: Assessing {CargoLedger.GoodyCrateFee} credit S&H fee.");
            }

            foreach ((CargoOrder order, string what) in dispatch.Adjusted)
            {
                Tell(order, $"Order #{order.Id} ({order.PackName}) was changed by the market. {what}.");
            }

            foreach (CargoOrder order in dispatch.Shipped)
            {
                Tell(order, $"Cargo order #{order.Id} has shipped. {order.Price} credits have been charged to your bank account.");
            }

            foreach ((CargoOrder order, int needed) in dispatch.Unpaid)
            {
                Tell(order, $"Cargo order #{order.Id} rejected due to lack of funds. Credits required: {needed}");
            }
        }

        private static void Tell(CargoOrder order, string text)
        {
            if (order.IsPrivate && SubSystems.TryGet(out EconomySubSystem economy))
            {
                economy.ServerTellCarriers(new CrewRecordId(order.OrderedByRecord), text);
            }
        }
    }
}
