using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cargo;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    // Guards: the cargo budget's rules (cargo.md §2–§4) and the packing-slip audit: orders wait in the cart and are paid when they are sent for, a request needs an authorised approval first, a denial costs nothing, every credit that moves is a ledger line, the bank's grant and payroll appear among them in order, and shipped orders fall due after the delivery delay · Not cheaper because: already the cheapest tier (plain C#, no scene)
    public class CargoLedgerTests
    {
        private SupplyCatalog _catalog;
        private CargoLedger _ledger;
        private DepartmentBudget _budget;
        private int _round = 1;

        /// <summary>How long the shuttle takes.</summary>
        private const int Trip = 60;

        [SetUp]
        public void SetUp()
        {
            _catalog = SupplyCatalog.Create(
                new[] { "Medical", "Security" },
                new[]
                {
                    SupplyPack.Create("medical", "Medical", "Medical resupply", 200, new[] { Item("Medkit"), Item("Medkit"), Item("HealthScanner") },
                        department: Department.Medical),
                    SupplyPack.Create("armor", "Security", "Armor plates", 900, new[] { Item("ArmorVest") }, AccessLevel.Security),
                    SupplyPack.Create("mug", "Medical", "Coffee mug", 25, new[] { Item("Mug") }, goody: true, coupons: CouponRarity.Standard),
                });
            _budget = new DepartmentBudget(Department.Cargo, 1000);
            _ledger = new CargoLedger();
            _ledger.Sync(_round, _catalog, _budget);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (SupplyPack pack in _catalog.Packs)
            {
                foreach (ObjectAssetReference reference in pack.Contents)
                {
                    Object.DestroyImmediate(reference);
                }
            }

            Object.DestroyImmediate(_catalog);
        }

        [Test]
        public void ACargoOrder_WaitsInTheCart_AndIsPaidAsTheShuttleLeavesCentCom()
        {
            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(0), "Ada", 7, 10, out CargoOrder order));
            Assert.AreEqual(CargoOrderState.Approved, order.State);
            _ledger.Tick();
            Assert.AreEqual(1000, _ledger.Balance, "Nothing is paid for what is in the cart");

            Send(10);
            Assert.AreEqual((CargoOrderState.Shipped, 10 + Trip), (order.State, order.DueAtSeconds));
            Assert.AreEqual(800, _ledger.Balance);
            Assert.AreEqual((-200, 800), (_ledger.Entries.Last().Delta, _ledger.Entries.Last().BalanceAfter), "It is its own ledger line");

            _ledger.MarkDelivered(order, 70);
            Assert.AreEqual(CargoOrderState.Delivered, order.State);
            Assert.IsEmpty(Ship(71).Shipped, "A delivered order isn't shipped again");
        }

        // Guards: tg parity, buy() stops when the shuttle has no free tile left.
        [Test]
        public void WhatTheShuttleHasNoRoomFor_StaysInTheCartUnpaid_AndABuyersGoodiesTakeOnePlace()
        {
            StationBank bank = OpenBank();
            bank.Credit(bank.Open(new CrewRecordId(7), "Ada", Department.Medical, PayGrade.Head).Holder, 1000, "Test");
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, 10, out CargoOrder first);
            _ledger.TryBuy(_catalog.At(2), new CrewRecordId(7), AccessMask.None, 10, out CargoOrder mug, 3);
            int before = _ledger.Balance;
            Assert.AreEqual(4, _ledger.Ship(11, Trip, 2).Shipped.Count, "A crate, and a case of three mugs");

            _ledger.TryOrder(_catalog.At(0), "Ada", 7, 12, out _, 3);
            Assert.AreEqual((2, 1), (_ledger.Ship(13, Trip, 2).Shipped.Count, _ledger.Cart.Count));
            Assert.AreEqual(before - (3 * 200), _ledger.Balance, "The one left behind isn't paid for");
            Assert.AreEqual((CargoOrderState.Shipped, CargoOrderState.Shipped), (first.State, mug.State));
        }

        // Guards: tg parity, a cart worth more than the budget.
        [Test]
        public void WhatCannotBePaidFor_StaysInTheCart_AndTheRestShips()
        {
            _ledger.TryOrder(_catalog.At(1), "Ada", 7, 10, out CargoOrder armor);
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, 10, out CargoOrder medical);
            CargoDispatch dispatch = Ship(11);
            Assert.AreEqual((CargoOrderState.Shipped, CargoOrderState.Approved), (armor.State, medical.State));
            Assert.AreEqual((medical, 200), dispatch.Unpaid.Single());
            Assert.AreEqual(100, _ledger.Balance);

            _ledger.MarkDelivered(armor, 80);
            Assert.IsEmpty(Ship(81).Shipped);
            _budget.Adjust(100);
            Send(82);
            Assert.AreEqual((CargoOrderState.Shipped, 0), (medical.State, _ledger.Balance), "Once there is money it goes");
        }

        // Guards: tg parity, taking things out of the cart before they ship and ordering many at once.
        [Test]
        public void TheCart_HoldsFiftyOfAPack_AndGivesThemUpAgain_ButNotADepartmentsOwn()
        {
            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(0), "Ada", 7, 10, out CargoOrder first, 48));
            Assert.AreEqual(CargoRefusal.None, _ledger.TryRequest(_catalog.At(0), "Bob", 8, 10, out CargoOrder asked, amount: 10));
            Assert.AreEqual((48, 2), (_ledger.AllLike(first.Id).Count, _ledger.AllLike(asked.Id).Count), "As many as there is room for");
            Assert.AreEqual(CargoRefusal.TooMany, _ledger.TryOrder(_catalog.At(0), "Ada", 7, 10, out _));

            List<CargoOrder> removed = new();
            Assert.AreEqual(CargoRefusal.None, _ledger.TryRemove(first.Id, 47, "Ada", 11, removed));
            Assert.AreEqual((47, CargoOrderState.Approved), (removed.Count, first.State), "The newest go first");

            _ledger.TryOrderForDepartment(_catalog.At(0), Department.Medical, "Cass", 9, 12, out CargoOrder free);
            removed.Clear();
            Assert.AreEqual(CargoRefusal.DepartmentsOwn, _ledger.TryRemove(free.Id, 1, "Ada", 13, removed));
            Assert.AreEqual(CargoRefusal.None, _ledger.TryClearCart("Ada", 13, removed));
            Assert.AreEqual((first, CargoOrderState.Approved), (removed.Single(), free.State));
            Assert.AreEqual(1000, _ledger.Balance, "None of it cost anything");

            Send(14);
            Assert.AreEqual(CargoRefusal.AlreadyShipped, _ledger.TryRemove(free.Id, 1, "Ada", 15, removed));
            Assert.IsTrue(_ledger.TryDenyAll("Ada", 16));
            Assert.AreEqual(CargoOrderState.Denied, asked.State);
        }

        // Guards: tg parity, goodies: only accounts buy them, at the plain price, and a sixth costs the buyer a crate.
        [Test]
        public void Goodies_AreForAccounts_AndMoreThanFiveCostTheirBuyerACrate()
        {
            StationBank bank = OpenBank();
            BankAccount account = bank.Open(new CrewRecordId(7), "Ada", Department.Medical, PayGrade.Head);
            bank.Credit(account.Holder, 1000 - account.Balance, "Test");
            Assert.AreEqual(CargoRefusal.GoodyNeedsAccount, _ledger.TryOrder(_catalog.At(2), "Ada", 7, 10, out _));
            Assert.AreEqual(CargoRefusal.GoodyNeedsAccount, _ledger.TryRequest(_catalog.At(2), "Ada", 7, 10, out _));
            Assert.IsEmpty(_ledger.Orders);

            int cargo = _ledger.Balance;
            Assert.AreEqual(CargoRefusal.None, _ledger.TryBuy(_catalog.At(2), new CrewRecordId(7), AccessMask.None, 10, out _, 6));
            Assert.AreEqual(1000, account.Balance, "Paid on delivery");
            CargoDispatch dispatch = Ship(11);
            Assert.AreEqual((6, 1), (dispatch.Shipped.Count, dispatch.Feed.Count));
            Assert.AreEqual(1000 - (6 * 25) - CargoLedger.GoodyCrateFee, account.Balance);
            Assert.GreaterOrEqual(_ledger.Balance, cargo);
        }

        // Guards: tg parity, a coupon takes its share off one order of its pack and is drawn by rarity.
        [Test]
        public void ACoupon_IsForOneOrderOfItsPack()
        {
            CargoCoupons coupons = new();
            coupons.Load("medical", 25);
            _ledger.TryOrder(_catalog.At(1), "Ada", 7, 10, out CargoOrder armor, 1, coupons);
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, 10, out CargoOrder first, 2, coupons);
            Assert.AreEqual((900, 150, 25), (armor.Price, first.Price, first.CouponPercent));
            Assert.AreEqual(200, _ledger.Orders.Last().Price, "The second pays in full");
            Assert.AreEqual(0, coupons.Next("medical"));

            Assert.IsTrue(CargoCoupons.TryDraw(_catalog.Packs, _ => 0, out SupplyPack pack, out int percent));
            Assert.AreEqual(("mug", 10), (pack.Id, percent), "Only what has coupons");
            Assert.IsTrue(CargoCoupons.TryDraw(_catalog.Packs, most => most - 1, out _, out percent));
            Assert.AreEqual(50, percent);
            Assert.IsFalse(CargoCoupons.TryDraw(new[] { _catalog.At(0) }, _ => 0, out _, out _));
        }

        // Guards: tg parity, what the Supply channel hears: that something was asked for, not what or why.
        [Test]
        public void TheRadio_HearsOfAnOrder_AtMostEveryHalfMinute()
        {
            Assert.AreEqual("A new order has been requested.", _ledger.Announce(1, 10));
            Assert.IsNull(_ledger.Announce(1, 39));
            Assert.AreEqual("3 orders have been requested.", _ledger.Announce(3, 40));
        }

        [Test]
        public void ARequest_WaitsForApproval_WhateverItCosts()
        {
            Assert.AreEqual(CargoRefusal.None, _ledger.TryRequest(_catalog.At(0), "Ada", 7, 10, out CargoOrder order));
            Assert.AreEqual(CargoOrderState.Pending, order.State);
            Assert.AreEqual(1000, _ledger.Balance);
            Assert.AreEqual(CargoRefusal.NoSuchPack, _ledger.TryRequest(null, "Ada", 7, 10, out _));
        }

        [Test]
        public void ARequest_WaitsInTheCart_OnceApproved()
        {
            Assert.AreEqual(CargoRefusal.None, _ledger.TryRequest(_catalog.At(1), "Ada", 7, 10, out CargoOrder order));
            Assert.AreEqual(CargoOrderState.Pending, order.State);
            Assert.AreEqual(1000, _ledger.Balance, "Nothing is deducted while it's pending");
            Assert.AreEqual(0, _ledger.Entries.Last().Delta, "The pending order is logged but moves nothing");
            Assert.IsEmpty(Ship(15).Shipped, "A pending order never ships");

            Assert.AreEqual(CargoRefusal.None, _ledger.TryApprove(order.Id, "Cass", 20));
            Assert.AreEqual(CargoOrderState.Approved, order.State);
            Assert.AreEqual("Cass", order.DecidedBy);
            Assert.AreEqual(1000, _ledger.Balance, "Not paid yet");
            StringAssert.Contains("approved by Cass", _ledger.Entries.Last().Text);
            Assert.AreEqual(CargoRefusal.NotPending, _ledger.TryApprove(order.Id, "Cass", 21), "Only once");
        }

        // Guards: tg parity, somebody ordering guns and opening the crate with the ID that ordered them.
        [Test]
        public void ALockedCrate_OpensForItsAccessAlone_NotForWhoeverOrderedIt()
        {
            SupplyPack armor = _catalog.At(1);
            _ledger.TryRequest(armor, "Bob", 8, 13, out CargoOrder asked);
            _ledger.TryApprove(asked.Id, "Ada", 14);
            CrateShipment crate = CrateShipment.Of(asked);
            Assert.AreEqual((true, AccessLevel.Security), (crate.IsSecure(armor), crate.LockAccess(armor)));
            Assert.AreEqual(new CrewRecordId(CrewRecordId.None), crate.Opener);

            OpenBank();
            _ledger.TryOrder(armor, "Cass", 9, 15, out CargoOrder charged, chargedTo: Department.Medical);
            Assert.AreEqual(AccessLevel.Security | AccessLevel.Medical, CrateShipment.Of(charged).LockAccess(armor), "The pack's and the payer's, both");
        }

        // Guards: tg parity, a head of staff at their own PDA.
        [Test]
        public void AHead_PaysFromTheirOwnDepartment_ForWhatTheyOrderAndApprove()
        {
            StationBank bank = OpenBank();
            DepartmentBudget medical = bank.BudgetOf(Department.Medical);
            medical.Adjust(1000 - medical.Balance);
            int cargo = _ledger.Balance;
            Assert.AreEqual((1000, cargo), (_ledger.BalanceOf(Department.Medical), _ledger.BalanceOf(Department.Cargo)));

            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(0), "Cass", 9, 10, out CargoOrder own, chargedTo: Department.Medical));
            Assert.AreEqual(CargoOrderState.Approved, own.State, "Straight in the cart");
            _ledger.TryRequest(_catalog.At(0), "Bob", 8, 11, out CargoOrder asked);
            Assert.AreEqual(CargoRefusal.None, _ledger.TryApprove(asked.Id, "Cass", 12, Department.Medical));
            _ledger.TryRequest(_catalog.At(0), "Bob", 8, 11, out CargoOrder another, chargedTo: Department.Medical);
            Assert.AreEqual(CargoRefusal.None, _ledger.TryApprove(another.Id, "Quinn", 12, Department.Cargo));
            Send(13);
            Assert.AreEqual((1000 - 400, cargo - 200), (medical.Balance, _ledger.Balance), "Whoever approves it away from the console pays");
        }

        [Test]
        public void ADepartmentsOrder_IsFree_GoesInTheCart_AndMakesItWait_UntilAHeadTakesItBack()
        {
            Assert.AreEqual((441, 468), (CargoLedger.DepartmentWaitSeconds(300), CargoLedger.DepartmentReward(300)), "/tg/'s sums");
            Assert.AreEqual(CargoRefusal.NotForDepartment, _ledger.TryOrderForDepartment(_catalog.At(1), Department.Medical, "Ada", 7, 10, out _));
            Assert.AreEqual(CargoRefusal.NotForDepartment, _ledger.TryOrderForDepartment(_catalog.At(1), Department.None, "Ada", 7, 10, out _));
            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrderForDepartment(_catalog.At(0), Department.Medical, "Ada", 7, 10, out CargoOrder order));
            Assert.AreEqual(1000, _ledger.Balance);
            Assert.AreEqual((Department.Medical, CargoOrderState.Approved), (order.Department, order.State));
            int wait = CargoLedger.DepartmentWaitSeconds(200);
            Assert.AreEqual(wait, _ledger.DepartmentWaitLeft(Department.Medical, 10));
            Assert.AreEqual(0, _ledger.DepartmentWaitLeft(Department.Security, 10), "Each department has its own wait");
            Assert.AreEqual(CargoRefusal.DepartmentWaits, _ledger.TryOrderForDepartment(_catalog.At(0), Department.Medical, "Ada", 7, 9 + wait, out _));
            Assert.IsFalse(_ledger.TryEndDepartmentWait(Department.Medical, 9 + wait));

            Assert.AreEqual(CargoRefusal.NoAuthority, _ledger.TryCancelForDepartment(order.Id, Department.Medical, "Ada", false, 20));
            Assert.AreEqual(CargoRefusal.NoSuchOrder, _ledger.TryCancelForDepartment(order.Id, Department.Security, "Cass", true, 20));
            Assert.AreEqual(CargoRefusal.None, _ledger.TryCancelForDepartment(order.Id, Department.Medical, "Cass", true, 20));
            Assert.AreEqual(CargoOrderState.Cancelled, order.State);
            Assert.IsEmpty(Ship(20).Shipped, "It never ships");

            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrderForDepartment(_catalog.At(0), Department.Medical, "Ada", 7, 21, out CargoOrder next), "and there is no wait left");
            Send(21);
            Assert.AreEqual(CargoRefusal.AlreadyShipped, _ledger.TryCancelForDepartment(next.Id, Department.Medical, "Cass", true, 22));
            _ledger.MarkDelivered(next, 81);
            Assert.AreEqual(CargoRefusal.AlreadyShipped, _ledger.TryCancelForDepartment(next.Id, Department.Medical, "Cass", true, 82));
            _ledger.PostDepartmentDelivery(next.Id, 90);
            Assert.AreEqual(1000 + CargoLedger.DepartmentReward(200), _ledger.Balance, "Central pays Cargo for the trip");
            Assert.IsTrue(_ledger.TryEndDepartmentWait(Department.Medical, 21 + wait));
            Assert.IsFalse(_ledger.TryEndDepartmentWait(Department.Medical, 21 + wait), "Told once");

            int later = 30 + wait;
            Assert.IsFalse(_ledger.TryResetDepartmentWait(Department.Medical, later), "It isn't waiting");
            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrderForDepartment(_catalog.At(0), Department.Medical, "Ada", 7, later, out _));
            Assert.IsTrue(_ledger.TryResetDepartmentWait(Department.Medical, later));
            Assert.AreEqual(0, _ledger.DepartmentWaitLeft(Department.Medical, later));
            Assert.IsTrue(_ledger.TryEndDepartmentWait(Department.Medical, later), "The department is still told");
        }

        [Test]
        public void Denied_CostsNothing()
        {
            _ledger.TryRequest(_catalog.At(1), "Ada", 7, 10, out CargoOrder order);
            Assert.AreEqual(CargoRefusal.None, _ledger.TryDeny(order.Id, "Cass", 15));
            Assert.AreEqual(CargoOrderState.Denied, order.State);
            Assert.AreEqual(1000, _ledger.Balance);
            StringAssert.Contains("denied by Cass", _ledger.Entries.Last().Text);
        }

        [Test]
        public void TheBanksGrantAndPayroll_AreLedgerLines_InTheOrderTheMoneyMoved()
        {
            _budget.Post(300, BudgetLineKind.Grant, "Station grant", 500);
            _budget.Post(300, BudgetLineKind.Payroll, "Payroll: 2 crew", -100);
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, 310, out _);
            Send(320);
            _budget.Post(600, BudgetLineKind.Grant, "Station grant", 500);
            _ledger.Tick();

            CollectionAssert.AreEqual(
                new[] { CargoLedgerKind.Grant, CargoLedgerKind.Payroll, CargoLedgerKind.Order, CargoLedgerKind.Shipped, CargoLedgerKind.Grant },
                _ledger.Entries.Select(e => e.Kind).ToArray());
            CollectionAssert.AreEqual(new[] { 1500, 1400, 1400, 1200, 1700 }, _ledger.Entries.Select(e => e.BalanceAfter).ToArray());
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, _ledger.Entries.Select(e => e.Number).ToArray());

            _ledger.Tick();
            Assert.AreEqual(5, _ledger.Entries.Count, "Ticking again copies nothing twice");
        }

        [Test]
        public void NewRound_StartsOver()
        {
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, 10, out _);
            Send(10);
            _ledger.Sync(_round, _catalog, _budget);
            Assert.AreEqual(800, _ledger.Balance, "Same round keeps the books");

            _budget.Reset(0);
            _ledger.Sync(_round + 1, _catalog, _budget);
            Assert.AreEqual(0, _ledger.Balance, "The balance is the budget's, which the bank resets");
            Assert.IsEmpty(_ledger.Entries);
            Assert.IsEmpty(_ledger.Orders);
        }

        [Test]
        public void Manifest_CountsContentsInCatalogOrder()
        {
            Assert.AreEqual("2× Medkit, 1× Health Scanner", SupplyManifest.Describe(_catalog.At(0)));
            Assert.AreEqual("M4 Magazine", SupplyManifest.Readable("M4Magazine"));
            Assert.AreEqual("ID Card", SupplyManifest.Readable("IDCard"));
        }

        [Test]
        public void Paperwork_PostsOnceForADeliveredOrder_WithItsVerdict()
        {
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, 10, out CargoOrder good);
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, 11, out CargoOrder bad);
            PaperworkVerdict approved = PackingSlipAudit.Judge(ManifestError.None, true, false, good.Cost);
            Send(12);
            Assert.IsFalse(_ledger.PostPaperwork(good.Id, approved, true, 20), "Nothing to settle before it's delivered");
            _ledger.MarkDelivered(good, 70);
            _ledger.MarkDelivered(bad, 71);

            int balance = _ledger.Balance;
            Assert.IsTrue(_ledger.PostPaperwork(good.Id, approved, true, 80));
            Assert.AreEqual(CargoOrderState.Received, good.State);
            Assert.AreEqual(balance + approved.Delta, _ledger.Balance);
            StringAssert.Contains("paperwork returned. Good stamp job", _ledger.Entries.Last().Text);
            Assert.IsFalse(_ledger.PostPaperwork(good.Id, approved, true, 81), "Once only");

            PaperworkVerdict missed = PackingSlipAudit.Judge(ManifestError.MissingItem, true, false, bad.Cost);
            Assert.IsTrue(_ledger.PostPaperwork(bad.Id, missed, true, 82));
            Assert.Less(_ledger.Entries.Last().Delta, 0, "A bad stamp job costs");
            Assert.IsFalse(_ledger.PostPaperwork(bad.Id, PackingSlipAudit.Judge(ManifestError.None, false, false, 200), true, 83));
        }

        // Guards: tg parity, a fine the budget can't pay in full.
        [TestCase(95, 0)]
        [TestCase(96, -96)]
        public void Paperwork_APenaltyIsTakenWhole_OrNotAtAll(int held, int taken)
        {
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, 10, out CargoOrder order);
            Send(15);
            _ledger.MarkDelivered(order, 70);
            _budget.Adjust(held - _budget.Balance);
            PaperworkVerdict bad = PackingSlipAudit.Judge(ManifestError.None, false, true, order.Cost);
            Assert.AreEqual(-96, bad.Delta);
            Assert.IsTrue(_ledger.PostPaperwork(order.Id, bad, false, 80));
            Assert.AreEqual((held + taken, taken), (_ledger.Balance, _ledger.Entries.Last().Delta));
        }

        // Guards: tg parity, what can be wrong with a slip, and with which crates.
        [Test]
        public void ASlip_CanHaveSeveralMistakes_ButNotThoseItsCrateRulesOut()
        {
            Assert.AreEqual(ManifestError.WrongStation | ManifestError.Unlisted, PackingSlipAudit.Roll(true, true, true, _ => true), "Never both kinds of wrong contents");
            Assert.AreEqual(ManifestError.WrongStation, PackingSlipAudit.Roll(true, false, true, _ => true), "nor one for the other");
            Assert.AreEqual(ManifestError.None, PackingSlipAudit.Roll(false, false, false, _ => true));
            Assert.AreEqual(ManifestError.None, PackingSlipAudit.Roll(true, true, true, _ => false));
            int roll = 0;
            Assert.AreEqual(ManifestError.MissingItem, PackingSlipAudit.Roll(true, true, true, _ => ++roll == 3));
            Assert.IsFalse(PackingSlipAudit.CanMisname(300));
            Assert.IsTrue(PackingSlipAudit.CanMisname(301));
            Assert.AreEqual((1, 1, 2), (PackingSlipAudit.Lost(1), PackingSlipAudit.Lost(19), PackingSlipAudit.Lost(20)));
            Assert.AreEqual((1, 5), (PackingSlipAudit.MostUnlisted(1), PackingSlipAudit.MostUnlisted(11)));
        }

        [Test]
        public void PaperworkAudit_GoodAndBadStampJobs()
        {
            // Only approval and denial count; any number of the right one is good, one of the wrong one is bad.
            Assert.AreEqual(PaperworkOutcome.NotStamped, PackingSlipAudit.Judge(ManifestError.None, false, false, 200).Outcome);
            Assert.AreEqual(PaperworkOutcome.Good, PackingSlipAudit.Judge(ManifestError.None, true, false, 200).Outcome);
            Assert.AreEqual(PaperworkOutcome.Bad, PackingSlipAudit.Judge(ManifestError.None, false, true, 200).Outcome);
            Assert.AreEqual(PaperworkOutcome.Bad, PackingSlipAudit.Judge(ManifestError.None, true, true, 200).Outcome, "a stray denial spoils it");
            Assert.AreEqual(PaperworkOutcome.Good, PackingSlipAudit.Judge(ManifestError.WrongStation, false, true, 200).Outcome);
            Assert.AreEqual(PaperworkOutcome.Bad, PackingSlipAudit.Judge(ManifestError.Unlisted, true, false, 200).Outcome);
            Assert.AreEqual(PaperworkOutcome.Bad, PackingSlipAudit.Judge(ManifestError.MissingItem, true, true, 200).Outcome, "a stray approval spoils it");

            Assert.AreEqual(24, PackingSlipAudit.Judge(ManifestError.None, true, false, 200).Delta, "/tg/'s 12% of the price");
            Assert.AreEqual(120, PackingSlipAudit.Judge(ManifestError.None, true, false, 5000).Delta, "and no more than this");
            Assert.AreEqual(248, PackingSlipAudit.Judge(ManifestError.MissingItem, false, true, 200).Delta, "a caught mistake is refunded with 24% on top");
            Assert.AreEqual(5240, PackingSlipAudit.Judge(ManifestError.MissingItem, false, true, 5000).Delta);
            Assert.AreEqual(-96, PackingSlipAudit.Judge(ManifestError.None, false, true, 200).Delta, "a bad job costs 48%");
            Assert.AreEqual(-480, PackingSlipAudit.Judge(ManifestError.None, false, true, 5000).Delta);
        }

        // Guards: economy.md §6, a request its asker's department pays for.
        [Test]
        public void ARequestChargedToADepartment_TakesItsMoneyWhenItShips_AndNeedsTheAccessOfALockedPack()
        {
            StationBank bank = OpenBank();
            DepartmentBudget medical = bank.BudgetOf(Department.Medical);
            int cargo = _ledger.Balance;
            int held = medical.Balance;
            Assert.AreEqual(CargoRefusal.NoPackAccess,
                _ledger.TryRequest(_catalog.At(1), "Ada", 7, 10, out _, "guns", Department.Medical, new AccessMask(AccessLevel.Medical)));
            Assert.AreEqual(CargoRefusal.None, _ledger.TryRequest(_catalog.At(0), "Ada", 7, 10, out CargoOrder order, " out of <b>pills\n", Department.Medical));
            Assert.AreEqual("out of bpills", order.Reason, "No markup in a player's words");
            Assert.AreEqual(CargoRefusal.None, _ledger.TryApprove(order.Id, "Cass", 20));
            Assert.AreEqual(held, medical.Balance, "Nothing leaves before it ships");
            Send(20);
            Assert.AreEqual(held - 200, medical.Balance);
            Assert.AreEqual(cargo, _ledger.Balance);
            StringAssert.Contains("charged to Medical", _ledger.Entries.Last().Text);
            CrateShipment crate = CrateShipment.Of(order);
            Assert.IsTrue(crate.IsSecure(_catalog.At(0)), "Its crate locks");
            Assert.AreEqual(AccessLevel.Medical, crate.LockAccess(_catalog.At(0)), "and the department opens it");

            medical.Adjust(-medical.Balance);
            _ledger.TryRequest(_catalog.At(0), "Ada", 7, 30, out CargoOrder dear, null, Department.Medical);
            _ledger.MarkDelivered(order, 80);
            Assert.AreEqual(CargoRefusal.None, _ledger.TryApprove(dear.Id, "Cass", 81));
            Assert.IsEmpty(Ship(82).Shipped, "Cargo's own money doesn't stand in");
        }

        // Guards: economy.md §6, a private purchase.
        [Test]
        public void APrivatePurchase_CostsATenthMore_WhichCargoKeeps_AndIsLockedToItsBuyer()
        {
            StationBank bank = OpenBank();
            CrewRecordId ada = new(7);
            BankAccount account = bank.Open(ada, "Ada", Department.Medical, PayGrade.Head);
            int cargo = _ledger.Balance;
            int held = account.Balance;
            Assert.AreEqual(CargoRefusal.NoCard, _ledger.TryBuy(_catalog.At(0), default, AccessMask.None, 10, out _));
            Assert.AreEqual(CargoRefusal.NoAccount, _ledger.TryBuy(_catalog.At(0), new CrewRecordId(8), AccessMask.None, 10, out _));
            Assert.AreEqual(CargoRefusal.NoPackAccess, _ledger.TryBuy(_catalog.At(1), ada, AccessMask.None, 10, out _));
            Assert.AreEqual(held, account.Balance, "A refusal takes nothing");

            Assert.AreEqual(CargoRefusal.None, _ledger.TryBuy(_catalog.At(0), ada, AccessMask.None, 10, out CargoOrder order));
            Assert.AreEqual(CargoOrderState.Approved, order.State, "It needs no approval");
            Send(10);
            Assert.AreEqual(held - 220, account.Balance);
            Assert.AreEqual(cargo + 20, _ledger.Balance);
            CrateShipment crate = CrateShipment.Of(order);
            Assert.AreEqual((true, AccessLevel.None, ada), (crate.IsSecure(_catalog.At(0)), crate.LockAccess(_catalog.At(0)), crate.Opener));
        }

        private void Send(int seconds) => Assert.IsNotEmpty(Ship(seconds).Shipped);

        private CargoDispatch Ship(int seconds) => _ledger.Ship(seconds, Trip, 30);

        private StationBank OpenBank()
        {
            StationBank bank = new(new System.Random(1));
            _budget = bank.BudgetOf(Department.Cargo);
            _budget.Adjust(1000);
            _ledger.Sync(_round, _catalog, _budget, bank);
            return bank;
        }

        private static ObjectAssetReference Item(string name)
        {
            ObjectAssetReference reference = ScriptableObject.CreateInstance<ObjectAssetReference>();
            reference.name = name;
            reference.Id = name;
            return reference;
        }
    }
}
