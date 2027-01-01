using System.Collections.Generic;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The console's cart (cargo.md §2), changing it and calling the shuttle that buys it, and the coupons put in the console.
    /// </summary>
    public sealed partial class CargoConsoleController
    {
        private readonly CargoCoupons _coupons = new();
        private readonly List<CargoOrder> _removed = new();

        /// <summary>
        /// Server: has <paramref name="amount"/> of what order <paramref name="orderId"/> is for in the cart. More of it are the
        /// actor's own orders, as in /tg/; fewer takes out the newest.
        /// </summary>
        public CargoRefusal ServerSetAmount(int orderId, int amount, NetworkConnection actor)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = ReadyLedger(out int seconds);
            CargoOrder order = ledger.Find(orderId);
            int now = ledger.AllLike(orderId).Count;
            bool authorised = IsPowered && HasApprovalAccess(actor);
            CargoRefusal refusal = CargoRefusal.None;
            _removed.Clear();
            if (amount < now || !authorised || order is not { State: CargoOrderState.Approved })
            {
                refusal = ledger.TryRemove(orderId, now - Mathf.Max(0, amount), ActorName(actor), authorised, seconds, _removed);
            }
            else if (amount > now && !order.IsPrivate && order.ChargedTo == Department.None && order.Department == Department.None)
            {
                refusal = ledger.TryOrder(_catalog.At(_catalog.IndexOf(order.PackId)), ActorName(actor), CardRecord(actor), true, seconds,
                    out CargoOrder _, amount - now, _coupons);
            }

            return Finish(refusal, GiveCouponsBack(_removed.Count > 0 ? $"{order?.PackName} taken out of the cart." : string.Empty));
        }

        /// <summary>Server: takes everything out of the cart but what departments ordered.</summary>
        public CargoRefusal ServerClearCart(NetworkConnection actor)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = ReadyLedger(out int seconds);
            _removed.Clear();
            CargoRefusal refusal = ledger.TryClearCart(ActorName(actor), IsPowered && HasApprovalAccess(actor), seconds, _removed);
            return Finish(refusal, GiveCouponsBack("The cart is empty."));
        }

        public CargoRefusal ServerDenyAll(NetworkConnection actor)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = ReadyLedger(out int seconds);
            CargoRefusal refusal = !IsPowered || !HasApprovalAccess(actor) ? CargoRefusal.NoAuthority
                : ledger.TryDenyAll(ActorName(actor), seconds) ? CargoRefusal.None : CargoRefusal.NoSuchOrder;
            return Finish(refusal, "Every pending order denied.");
        }

        /// <summary>
        /// Server: calls the cargo shuttle from CentCom, or sends it back from the station (/tg/ <c>computer/cargo</c> <c>send</c>).
        /// Calling it prints the requisition form of what is in the cart.
        /// </summary>
        public CargoRefusal ServerSendShuttle(NetworkConnection actor)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoShuttleAuthority;
            CargoLedger ledger = ReadyLedger(out int _);
            if (!IsPowered || !HasApprovalAccess(actor))
            {
                return Finish(CargoRefusal.NoShuttleAuthority, string.Empty);
            }

            if (!SubSystems.TryGet(out CargoShuttleSubSystem shuttle))
            {
                return Finish(CargoRefusal.NoShuttle, string.Empty);
            }

            bool isCall = shuttle.ServerPlace == CargoShuttlePlace.CentCom;
            CargoRefusal refusal = shuttle.ServerSend(transform.position);
            if (refusal == CargoRefusal.None && isCall && ledger.Cart.Count > 0)
            {
                PrintRequisition(RequisitionForm.Rows(ledger.Cart, _catalog));
            }

            return Finish(refusal, isCall ? "The supply shuttle has been called and will arrive in 1 minute." : "The supply shuttle is departing.");
        }

        /// <summary>Server: puts a coupon in the console, for the next order of its pack.</summary>
        public bool ServerApplyCoupon(Item item)
        {
            if (this.RefuseOnClient()) return false;
            if (!IsPowered || item == null || !item.TryGetComponent(out CargoCoupon coupon) || coupon.PackId.Length == 0)
            {
                return false;
            }

            _coupons.Load(coupon.PackId, coupon.Percent);
            Notice($"Coupon for {coupon.PackName} applied!");
            ConsoleAudio.ServerPlay(ConsoleAudio.SynthYes, transform.position);
            ItemLifecycle.ServerDelete(item);
            RefreshAllViewers();
            return true;
        }

        private CargoLedger ReadyLedger(out int seconds)
        {
            CargoLedger ledger = Ledger;
            CurrentRound(out seconds);
            ledger.Tick();
            return ledger;
        }

        private CargoRefusal Finish(CargoRefusal refusal, string notice)
        {
            if (refusal == CargoRefusal.None)
            {
                if (notice.Length > 0)
                {
                    Notice(notice);
                }

                ConsoleAudio.ServerPlay(ConsoleAudio.Click, transform.position);
            }

            Refuse(refusal);
            RefreshAllViewers();
            return refusal;
        }

        /// <summary>The coupons on what was just taken out drop in front of the console.</summary>
        private string GiveCouponsBack(string notice)
        {
            bool any = false;
            foreach (CargoOrder order in _removed)
            {
                if (order.CouponPercent > 0)
                {
                    CargoCoupon.ServerDrop(_catalog.At(_catalog.IndexOf(order.PackId)), order.CouponPercent, Front);
                    any = true;
                }
            }

            return any ? "Coupon refunded." : notice;
        }

        private Vector3 Front => transform.position + (transform.forward * 0.75f);

        private void PrintRequisition(List<(string Name, string Details)> form)
        {
            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            // Turned to be read by whoever stands at the console.
            Item sheet = items.SpawnItemAtRest(Items.Paper, Front, transform.eulerAngles.y + 180f);
            if (sheet != null && sheet.TryGetComponent(out NetworkedCanvas canvas))
            {
                RequisitionForm.ServerPrint(canvas, form);
            }
        }

        /// <summary>Clicking the console with a coupon in hand puts it in.</summary>
        private sealed class ApplyCouponInteraction : IInteraction, IHeldItemInteraction
        {
            private readonly CargoConsoleController _console;

            public ApplyCouponInteraction(CargoConsoleController console) => _console = console;

            /// <summary>Above opening the console (60).</summary>
            public int Priority => 61;

            public string GetName(InteractionEvent interactionEvent) => "Apply coupon";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Give);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _console != null && _console.IsPowered
                && interactionEvent.Source is Item held && held.TryGetComponent(out CargoCoupon _)
                && interactionEvent.Source.GetRootSource() is Hand
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _console.IsServerInitialized)
                {
                    _console.ServerApplyCoupon(interactionEvent.Source as Item);
                }

                return false;
            }
        }
    }
}
