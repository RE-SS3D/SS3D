using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// A coupon off the back of a cigarette pack (cargo.md §3, /tg/ <c>coupon.dm</c>): put in an ordering console, it takes its
    /// share off the next order of its pack.
    /// </summary>
    public sealed class CargoCoupon : NetworkActor, IExamineNameProvider
    {
        private readonly SyncVar<int> _percent = new();
        private readonly SyncVar<string> _packName = new(string.Empty);

        /// <summary>Server: the pack it is for; empty for one nobody printed anything on.</summary>
        public string PackId { get; private set; } = string.Empty;

        public int Percent => _percent.Value;

        public string PackName => _packName.Value;

        /// <summary>
        /// Server: prints a coupon for a pack Cargo sells this round, drawn by /tg/'s odds, in <paramref name="hand"/>. False when Cargo
        /// has nothing to give one for, or the hand doesn't take it.
        /// </summary>
        public static bool ServerPrintFor(Hand hand)
        {
            SupplyCatalog rules = CargoLedger.Shared.Rules;
            if (rules == null || !CargoCoupons.TryDraw(rules.Packs, most => Random.Range(0, most), out SupplyPack pack, out int percent)
                || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return false;
            }

            Item item = items.SpawnItemInContainer(Items.CargoCoupon, hand.Container);
            return item != null && item.TryGetComponent(out CargoCoupon coupon) && coupon.ServerSet(pack, percent);
        }

        /// <summary>Server: lays a coupon down at <paramref name="at"/>, such as one a cancelled order gives back.</summary>
        public static void ServerDrop(SupplyPack pack, int percent, Vector3 at)
        {
            if (pack != null && SubSystems.TryGet(out ItemSubSystem items)
                && items.SpawnItemAtRest(Items.CargoCoupon, at) is { } item && item.TryGetComponent(out CargoCoupon coupon))
            {
                coupon.ServerSet(pack, percent);
            }
        }

        public string ExamineName(string name) => Percent == 0
            ? name
            : ExamineText.Get(ExamineCargoKeys.Coupon, ExamineCargoKeys.CouponFallback, Percent, PackName);

        private bool ServerSet(SupplyPack pack, int percent)
        {
            if (this.RefuseOnClient()) return false;
            PackId = pack.Id;
            _packName.Value = pack.Name;
            _percent.Value = percent;
            return true;
        }
    }
}
