using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>What an order puts on its crate besides the goods (cargo.md §5): the label, the packing slip, and whose ID the lock answers to.</summary>
    public sealed class CrateShipment
    {
        public int OrderId { get; set; }

        /// <summary>Who ordered or bought it; empty when nobody knows.</summary>
        public string OrderedBy { get; set; } = string.Empty;

        /// <summary>Who Cargo ordered it for; empty when that is whoever ordered it.</summary>
        public string Recipient { get; set; } = string.Empty;

        public string Reason { get; set; } = string.Empty;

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

        /// <summary>The name that goes with <see cref="Opener"/>; empty for none.</summary>
        public string OpenerName { get; set; } = string.Empty;

        /// <summary>Whose signature the slip wants.</summary>
        public string SignedForBy => Recipient.Length > 0 ? Recipient : OrderedBy;

        public static CrateShipment Of(CargoOrder order, SupplyPack pack)
        {
            // A crate locked to a department is that department's alone when Cargo ordered it for itself or for a friend.
            bool ordererOpens = order.IsPrivate || pack.LockAccess == AccessLevel.None || order.OrdererMayUnlock;
            bool forAnother = order.RecipientRecord != CrewRecordId.None;
            uint opener = forAnother ? order.RecipientRecord : order.OrderedByRecord;
            // The label and slip name the orderer only when the ledger has a name for them, never its "Unknown".
            string orderedBy = CargoLedger.IsNamed(order.OrderedBy) ? order.OrderedBy : string.Empty;
            return new CrateShipment
            {
                OrderId = order.Id,
                OrderedBy = orderedBy,
                Recipient = order.Recipient,
                Reason = order.Reason,
                ApprovedBy = order.DecidedBy,
                Opener = new CrewRecordId(ordererOpens ? opener : CrewRecordId.None),
                OpenerName = forAnother ? order.Recipient : orderedBy,
                Department = order.Department,
                ChargedTo = order.ChargedTo,
                IsPrivate = order.IsPrivate,
                Price = order.Price,
            };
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
