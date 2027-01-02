using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Paper;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The console's cart (cargo.md §2), changing it and calling the shuttle that buys it, and the coupons put in the console.
    /// </summary>
    public sealed partial class CargoConsole
    {
        private readonly CargoCoupons _coupons = new();
        private readonly List<CargoOrder> _removed = new();

        /// <summary>
        /// Server: has <paramref name="amount"/> of what order <paramref name="orderId"/> is for in the cart. More of it are the
        /// card holder's own orders, as in /tg/; fewer takes out the newest.
        /// </summary>
        public CargoRefusal ServerSetAmount(int orderId, int amount, IDCard card)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = ReadyLedger(out int seconds);
            CargoOrder order = ledger.Find(orderId);
            int now = ledger.AllLike(orderId).Count;
            CargoRefusal refusal = CargoRefusal.None;
            _removed.Clear();
            if (!IsPowered)
            {
                refusal = CargoRefusal.NoAuthority;
            }
            else if (amount < now || order is not { State: CargoOrderState.Approved })
            {
                refusal = ledger.TryRemove(orderId, now - Mathf.Max(0, amount), NameOn(card), seconds, _removed);
            }
            else if (amount > now && !order.IsPrivate && order.ChargedTo == Department.None && order.Department == Department.None)
            {
                refusal = ledger.TryOrder(_catalog.At(_catalog.IndexOf(order.PackId)), NameOn(card), RecordOn(card), seconds,
                    out CargoOrder _, amount - now, _coupons);
            }

            return Finish(refusal, GiveCouponsBack(_removed.Count > 0 ? $"{order?.PackName} taken out of the shipment" : string.Empty));
        }

        /// <summary>Server: takes everything out of the cart but what departments ordered.</summary>
        public CargoRefusal ServerClearCart(IDCard card)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = ReadyLedger(out int seconds);
            _removed.Clear();
            CargoRefusal refusal = IsPowered ? ledger.TryClearCart(NameOn(card), seconds, _removed) : CargoRefusal.NoAuthority;
            return Finish(refusal, GiveCouponsBack("Nothing is in the shipment now"));
        }

        public CargoRefusal ServerDenyAll(IDCard card)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = ReadyLedger(out int seconds);
            CargoRefusal refusal = !IsPowered ? CargoRefusal.NoAuthority
                : ledger.TryDenyAll(NameOn(card), seconds) ? CargoRefusal.None : CargoRefusal.NoSuchOrder;
            return Finish(refusal, "Every request denied");
        }

        /// <summary>
        /// Server: calls the cargo shuttle from CentCom, or sends it back from the station (/tg/ <c>computer/cargo</c> <c>send</c>).
        /// Calling it prints the requisition form of what is in the cart.
        /// </summary>
        public CargoRefusal ServerSendShuttle()
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = ReadyLedger(out int _);
            if (!IsPowered)
            {
                return Finish(CargoRefusal.NoAuthority, string.Empty);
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

            return Finish(refusal, isCall ? "The shuttle has been called and arrives in a minute" : "The shuttle is leaving for CentCom");
        }

        /// <summary>Server: lends the shuttle to CentCom, which asked for it (/tg/ <c>computer/cargo</c> <c>loan</c>).</summary>
        public CargoRefusal ServerLendShuttle()
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            ReadyLedger(out int _);
            CargoRefusal refusal = !IsPowered ? CargoRefusal.NoAuthority
                : SubSystems.TryGet(out CargoShuttleSubSystem shuttle) ? shuttle.ServerLend(transform.position) : CargoRefusal.NoShuttle;
            return Finish(refusal, "The supply shuttle has been loaned to CentCom");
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
            ConsoleAudio.ServerPlay(ConsoleAudio.SynthYes, transform.position);
            Answer(CargoRefusal.None, $"Coupon for {coupon.PackName} applied!");
            ItemLifecycle.ServerDelete(item);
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
                ConsoleAudio.ServerPlay(ConsoleAudio.Click, transform.position);
            }

            return Answer(refusal, notice);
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
            private readonly CargoConsole _console;

            public ApplyCouponInteraction(CargoConsole console) => _console = console;

            /// <summary>Above working the computer (60).</summary>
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
