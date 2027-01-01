using System.Collections.Generic;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>What an order puts on its crate besides the goods (cargo.md §5): the label, the packing slip, and whose ID the lock answers to.</summary>
    public sealed class CrateShipment
    {
        public int OrderId { get; set; }

        /// <summary>Every order in it when that is several ("#3, #4"); empty for one.</summary>
        public string OrderNumbers { get; set; } = string.Empty;

        /// <summary>Who ordered or bought it; empty when nobody knows.</summary>
        public string OrderedBy { get; set; } = string.Empty;

        public string ApprovedBy { get; set; } = string.Empty;

        /// <summary>The card a secure crate opens for; none when only its access does.</summary>
        public CrewRecordId Opener { get; set; }

        /// <summary>The department that gets it free, and the only place it opens.</summary>
        public Department Department { get; set; }

        /// <summary>The department whose budget paid: its people can open the crate.</summary>
        public Department ChargedTo { get; set; }

        /// <summary>Bought with somebody's own money: the crate is theirs alone.</summary>
        public bool IsPrivate { get; set; }

        /// <summary>What was paid; 0 for the pack's own price.</summary>
        public int Price { get; set; }

        public static CrateShipment Of(CargoOrder order, SupplyPack pack)
        {
            // A crate locked to a department is that department's alone when Cargo ordered it for itself.
            bool ordererOpens = order.IsPrivate || pack.LockAccess == AccessLevel.None || order.OrdererMayUnlock;
            // The label and slip name the orderer only when the ledger has a name for them, never its "Unknown".
            string orderedBy = CargoLedger.IsNamed(order.OrderedBy) ? order.OrderedBy : string.Empty;
            return new CrateShipment
            {
                OrderId = order.Id,
                OrderedBy = orderedBy,
                ApprovedBy = order.DecidedBy,
                Opener = new CrewRecordId(ordererOpens ? order.OrderedByRecord : CrewRecordId.None),
                Department = order.Department,
                ChargedTo = order.ChargedTo,
                IsPrivate = order.IsPrivate,
                Price = order.Price,
            };
        }

        /// <summary>One buyer's goodies, shipped together.</summary>
        public static CrateShipment OfGoodies(IReadOnlyList<CargoOrder> orders, SupplyPack pack)
        {
            CrateShipment shipment = Of(orders[0], pack);
            List<string> numbers = new();
            shipment.Price = 0;
            foreach (CargoOrder order in orders)
            {
                numbers.Add("#" + order.Id);
                shipment.Price += order.Price;
            }

            shipment.OrderNumbers = orders.Count > 1 ? string.Join(", ", numbers) : string.Empty;
            return shipment;
        }

        /// <summary>
        /// Whether it ships with the ID lock: as its pack does, and always when somebody else than Cargo paid, as in /tg/. Never a
        /// wooden crate.
        /// </summary>
        public bool IsSecure(SupplyPack pack) =>
            pack.IsSecure || ((IsPrivate || ChargedTo != Department.None) && SupplyCrateStyles.CanBeSecure(pack.CrateStyle));

        /// <summary>The access that opens it besides <see cref="Opener"/>; none for a private purchase.</summary>
        public AccessLevel LockAccess(SupplyPack pack)
        {
            if (IsPrivate)
            {
                return AccessLevel.None;
            }

            return pack.LockAccess != AccessLevel.None || ChargedTo == Department.None
                ? pack.LockAccess
                : (AccessLevel)AreaAccessDefaults.FromParentTag(ChargedTo.ToString()).Value;
        }
    }
}
