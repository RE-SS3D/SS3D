using FishNet.Connection;
using SS3D.Core;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.UI.MachineInterface
{
    /// <summary>Server: the bank account behind the ID a body presents, as a vending machine sees it.</summary>
    internal readonly struct VendingBuyer
    {
        private readonly string _jobName;

        private VendingBuyer(EconomySubSystem economy, BankAccount account, string jobName)
        {
            Economy = economy;
            Account = account;
            _jobName = jobName;
        }

        public EconomySubSystem Economy { get; }

        public BankAccount Account { get; }

        /// <summary>False with no ID presented, or one with no account behind it.</summary>
        public static bool TryResolve(NetworkConnection conn, out VendingBuyer buyer)
        {
            buyer = default;
            if (!MachineInterfaceOperatorResolver.TryResolveInventory(conn, out HumanInventory inventory)
                || !AccessCredentialResolver.TryResolveBoundRecord(inventory, out CrewRecordId recordId, out _)
                || !SubSystems.TryGet(out EconomySubSystem economy)
                || !economy.Bank.TryGetAccount(recordId, out BankAccount account)
                || !SubSystems.TryGet(out IdAccessSubSystem idAccess)
                || !idAccess.TryGetRecordView(recordId, out CrewRecord record))
            {
                return false;
            }

            buyer = new VendingBuyer(economy, account, record.JobName);
            return true;
        }

        /// <summary>What this buyer pays at a vendor that earns for <paramref name="vendorDepartment"/>.</summary>
        public int PriceFor(int listPrice, VendorTier tier, Department vendorDepartment) => VendorPricing.BuyerPrice(listPrice, tier,
            VendorPricing.HasStaffDiscount(Account.PayDepartment, _jobName, vendorDepartment));
    }
}
