using System.Linq;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cargo;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    // Guards: the cargo budget's rules (cargo.md §2–§4) and the packing-slip audit: under-threshold orders pay at once, over-threshold ones wait for an authorised approval and deduct only then, a denial costs nothing, every credit that moves is a ledger line, the bank's grant and payroll appear among them in order, and approved orders fall due after the delivery delay · Not cheaper because: already the cheapest tier (plain C#, no scene)
    public class CargoLedgerTests
    {
        private SupplyCatalog _catalog;
        private CargoLedger _ledger;
        private DepartmentBudget _budget;
        private int _round = 1;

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
                },
                deliverySeconds: 60);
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
        public void ACargoOrder_PaysAtOnce_WhateverItCosts_AndFallsDueAfterTheDelay()
        {
            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(0), "Ada", 7, true, 10, out CargoOrder order));
            Assert.AreEqual(CargoOrderState.Approved, order.State);
            Assert.AreEqual(800, _ledger.Balance);
            Assert.AreEqual(-200, _ledger.Entries.Last().Delta, "The order is its own ledger line");
            Assert.AreEqual(800, _ledger.Entries.Last().BalanceAfter);

            Assert.IsEmpty(_ledger.Tick(69), "Not due before the delivery delay");
            Assert.AreSame(order, _ledger.Tick(70).Single(), "Due once the delay has passed");

            _ledger.MarkDelivered(order, 70);
            Assert.AreEqual(CargoOrderState.Delivered, order.State);
            Assert.IsEmpty(_ledger.Tick(71), "A delivered order isn't due again");

            _budget.Adjust(200);
            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(1), "Ada", 7, true, 80, out CargoOrder dear));
            Assert.AreEqual(CargoOrderState.Approved, dear.State, "Cargo has no limit but the budget");
            Assert.AreEqual(100, _ledger.Balance);
        }

        [Test]
        public void ARequestFromAPda_WaitsForApproval_WhateverItCosts()
        {
            Assert.AreEqual(CargoRefusal.None, _ledger.TryRequest(_catalog.At(0), "Ada", 7, 10, out CargoOrder order));
            Assert.AreEqual(CargoOrderState.Pending, order.State);
            Assert.AreEqual(7, order.OrderedByRecord, "Its crate opens to the card that asked");
            Assert.AreEqual(1000, _ledger.Balance);
            Assert.AreEqual(CargoRefusal.NoSuchPack, _ledger.TryRequest(null, "Ada", 7, 10, out _));
        }

        [Test]
        public void AnyoneElsesOrder_WaitsForApproval_AndDeductsOnlyWhenApproved()
        {
            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(1), "Ada", 7, false, 10, out CargoOrder order));
            Assert.AreEqual(CargoOrderState.Pending, order.State);
            Assert.AreEqual(1000, _ledger.Balance, "Nothing is deducted while it's pending");
            Assert.AreEqual(0, _ledger.Entries.Last().Delta, "The pending order is logged but moves nothing");
            Assert.IsEmpty(_ledger.Tick(250), "A pending order never ships");

            Assert.AreEqual(CargoRefusal.NoAuthority, _ledger.TryApprove(order.Id, "Bob", 8, false, 20));
            Assert.AreEqual(CargoOrderState.Pending, order.State);

            Assert.AreEqual(CargoRefusal.None, _ledger.TryApprove(order.Id, "Cass", 9, true, 20));
            Assert.AreEqual(CargoOrderState.Approved, order.State);
            Assert.AreEqual("Cass", order.DecidedBy);
            Assert.AreEqual(100, _ledger.Balance);
            StringAssert.Contains("approved by Cass", _ledger.Entries.Last().Text);
            Assert.AreEqual(CargoRefusal.NotPending, _ledger.TryApprove(order.Id, "Cass", 9, true, 21), "Only once");
        }

        // Guards: a cargo technician ordering guns and opening the crate with the ID that ordered them.
        [Test]
        public void TheOrderersId_OpensADepartmentsCrate_OnlyWhenSomeoneElseApprovedIt()
        {
            _budget.Adjust(5000);
            _ledger.TryOrder(_catalog.At(1), "Ada", 7, true, 10, out CargoOrder own);
            Assert.IsFalse(own.OrdererMayUnlock, "Ordered on Cargo's own say");

            _ledger.TryRequest(_catalog.At(1), "Ada", 7, 11, out CargoOrder asked);
            _ledger.TryApprove(asked.Id, "Ada", 7, true, 12);
            Assert.IsFalse(asked.OrdererMayUnlock, "Asking first and approving it yourself is the same");

            _ledger.TryRequest(_catalog.At(1), "Bob", 8, 13, out CargoOrder crew);
            _ledger.TryApprove(crew.Id, "Ada", 7, true, 14);
            Assert.IsTrue(crew.OrdererMayUnlock, "Cargo let Bob have it");
        }

        [Test]
        public void ADepartmentsOrder_IsFree_ShipsAtOnce_AndMakesItWait_UntilAHeadTakesItBack()
        {
            Assert.AreEqual((441, 468), (CargoLedger.DepartmentWaitSeconds(300), CargoLedger.DepartmentReward(300)), "/tg/'s sums");
            Assert.AreEqual(CargoRefusal.NotForDepartment, _ledger.TryOrderForDepartment(_catalog.At(1), Department.Medical, "Ada", 7, 10, out _));
            Assert.AreEqual(CargoRefusal.NotForDepartment, _ledger.TryOrderForDepartment(_catalog.At(1), Department.None, "Ada", 7, 10, out _));
            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrderForDepartment(_catalog.At(0), Department.Medical, "Ada", 7, 10, out CargoOrder order));
            Assert.AreEqual(1000, _ledger.Balance);
            Assert.AreSame(order, _ledger.DepartmentOrderOnItsWay(Department.Medical));
            int wait = CargoLedger.DepartmentWaitSeconds(200);
            Assert.AreEqual(wait, _ledger.DepartmentWaitLeft(Department.Medical, 10));
            Assert.AreEqual(0, _ledger.DepartmentWaitLeft(Department.Security, 10), "Each department has its own wait");
            Assert.AreEqual(CargoRefusal.DepartmentWaits, _ledger.TryOrderForDepartment(_catalog.At(0), Department.Medical, "Ada", 7, 9 + wait, out _));
            Assert.IsFalse(_ledger.TryEndDepartmentWait(Department.Medical, 9 + wait));

            Assert.AreEqual(CargoRefusal.NoAuthority, _ledger.TryCancelForDepartment(order.Id, Department.Medical, "Ada", false, 20));
            Assert.AreEqual(CargoRefusal.NoSuchOrder, _ledger.TryCancelForDepartment(order.Id, Department.Security, "Cass", true, 20));
            Assert.AreEqual(CargoRefusal.None, _ledger.TryCancelForDepartment(order.Id, Department.Medical, "Cass", true, 20));
            Assert.AreEqual(CargoOrderState.Cancelled, order.State);
            Assert.IsEmpty(_ledger.Tick(500), "It never ships");

            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrderForDepartment(_catalog.At(0), Department.Medical, "Ada", 7, 21, out CargoOrder next), "and there is no wait left");
            _ledger.MarkDelivered(_ledger.Tick(81).Single(), 81);
            Assert.AreEqual(CargoRefusal.AlreadyShipped, _ledger.TryCancelForDepartment(next.Id, Department.Medical, "Cass", true, 82));
            _ledger.PostDepartmentDelivery(next.Id, 90);
            Assert.AreEqual(1000 + CargoLedger.DepartmentReward(200), _ledger.Balance, "Central pays Cargo for the trip");
            Assert.IsTrue(_ledger.TryEndDepartmentWait(Department.Medical, 21 + wait));
            Assert.IsFalse(_ledger.TryEndDepartmentWait(Department.Medical, 21 + wait), "Told once");
        }

        [Test]
        public void Denied_CostsNothing()
        {
            _ledger.TryOrder(_catalog.At(1), "Ada", 7, false, 10, out CargoOrder order);
            Assert.AreEqual(CargoRefusal.None, _ledger.TryDeny(order.Id, "Cass", true, 15));
            Assert.AreEqual(CargoOrderState.Denied, order.State);
            Assert.AreEqual(1000, _ledger.Balance);
            StringAssert.Contains("denied by Cass", _ledger.Entries.Last().Text);
        }

        [Test]
        public void CannotOverspend()
        {
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(0), "Ada", 7, true, 10, out _));
            }

            Assert.AreEqual(0, _ledger.Balance);
            Assert.AreEqual(CargoRefusal.CannotAfford, _ledger.TryOrder(_catalog.At(0), "Ada", 7, true, 11, out CargoOrder refused));
            Assert.IsNull(refused);

            _ledger.TryOrder(_catalog.At(1), "Ada", 7, false, 12, out CargoOrder pending);
            Assert.AreEqual(CargoRefusal.CannotAfford, _ledger.TryApprove(pending.Id, "Cass", 9, true, 13), "Approval checks the budget too");
            Assert.AreEqual(CargoOrderState.Pending, pending.State);
        }

        [Test]
        public void TheBanksGrantAndPayroll_AreLedgerLines_InTheOrderTheMoneyMoved()
        {
            _budget.Post(300, BudgetLineKind.Grant, "Station grant", 500);
            _budget.Post(300, BudgetLineKind.Payroll, "Payroll: 2 crew", -100);
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, true, 310, out _);
            _budget.Post(600, BudgetLineKind.Grant, "Station grant", 500);
            _ledger.Tick(601);

            CollectionAssert.AreEqual(
                new[] { CargoLedgerKind.Grant, CargoLedgerKind.Payroll, CargoLedgerKind.Order, CargoLedgerKind.Grant },
                _ledger.Entries.Select(e => e.Kind).ToArray());
            CollectionAssert.AreEqual(new[] { 1500, 1400, 1200, 1700 }, _ledger.Entries.Select(e => e.BalanceAfter).ToArray());
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, _ledger.Entries.Select(e => e.Number).ToArray());

            _ledger.Tick(601);
            Assert.AreEqual(4, _ledger.Entries.Count, "Ticking again copies nothing twice");
        }

        [Test]
        public void NewRound_StartsOver()
        {
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, true, 10, out _);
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
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, true, 10, out CargoOrder good);
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, true, 11, out CargoOrder bad);
            PaperworkVerdict approved = PackingSlipAudit.Judge(ManifestError.None, true, false, false, good.Cost);
            Assert.IsFalse(_ledger.PostPaperwork(good.Id, approved, true, 20), "Nothing to settle before it's delivered");
            _ledger.MarkDelivered(good, 70);
            _ledger.MarkDelivered(bad, 71);

            int balance = _ledger.Balance;
            Assert.IsTrue(_ledger.PostPaperwork(good.Id, approved, true, 80));
            Assert.AreEqual(CargoOrderState.Received, good.State);
            Assert.AreEqual(balance + approved.Delta, _ledger.Balance);
            StringAssert.Contains("paperwork returned. Good stamp job", _ledger.Entries.Last().Text);
            Assert.IsFalse(_ledger.PostPaperwork(good.Id, approved, true, 81), "Once only");

            PaperworkVerdict missed = PackingSlipAudit.Judge(ManifestError.MissingItem, true, false, false, bad.Cost);
            Assert.IsTrue(_ledger.PostPaperwork(bad.Id, missed, true, 82));
            Assert.Less(_ledger.Entries.Last().Delta, 0, "A bad stamp job costs");
            Assert.IsFalse(_ledger.PostPaperwork(bad.Id, PackingSlipAudit.Judge(ManifestError.None, false, false, false, 200), true, 83));
        }

        [Test]
        public void Paperwork_PenaltyNeverTakesTheBudgetBelowZero()
        {
            CargoOrder last = null;
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(0), "Ada", 7, true, 10 + i, out last));
            }

            Assert.AreEqual(0, _ledger.Balance, "Five 200-credit orders spend the 1000 budget");
            _ledger.MarkDelivered(last, 70);
            PaperworkVerdict bad = PackingSlipAudit.Judge(ManifestError.None, false, true, false, last.Cost);
            Assert.Less(bad.Delta, 0);
            Assert.IsTrue(_ledger.PostPaperwork(last.Id, bad, false, 80));
            Assert.AreEqual(0, _ledger.Balance, "The penalty takes what's left, never more");
            Assert.AreEqual(0, _ledger.Entries.Last().Delta);
        }

        [Test]
        public void PaperworkAudit_GoodAndBadStampJobs()
        {
            // Only approval and denial count; any number of the right one is good, one of the wrong one is bad.
            Assert.AreEqual(PaperworkOutcome.NotStamped, PackingSlipAudit.Judge(ManifestError.None, false, false, true, 200).Outcome);
            Assert.AreEqual(PaperworkOutcome.Good, PackingSlipAudit.Judge(ManifestError.None, true, false, false, 200).Outcome);
            Assert.AreEqual(PaperworkOutcome.Bad, PackingSlipAudit.Judge(ManifestError.None, false, true, false, 200).Outcome);
            Assert.AreEqual(PaperworkOutcome.Bad, PackingSlipAudit.Judge(ManifestError.None, true, true, false, 200).Outcome, "a stray denial spoils it");
            Assert.AreEqual(PaperworkOutcome.Good, PackingSlipAudit.Judge(ManifestError.WrongPack, false, true, false, 200).Outcome);
            Assert.AreEqual(PaperworkOutcome.Bad, PackingSlipAudit.Judge(ManifestError.WrongOrderer, true, false, false, 200).Outcome);
            Assert.AreEqual(PaperworkOutcome.Bad, PackingSlipAudit.Judge(ManifestError.MissingItem, true, true, false, 200).Outcome, "a stray approval spoils it");

            Assert.AreEqual(PackingSlipAudit.MinReward, PackingSlipAudit.Judge(ManifestError.None, true, false, false, 200).Delta, "a tenth, at least 25");
            Assert.AreEqual(100, PackingSlipAudit.Judge(ManifestError.MissingItem, false, true, false, 200).Delta, "a caught mistake refunds half");
            Assert.AreEqual(-PackingSlipAudit.MinPenalty, PackingSlipAudit.Judge(ManifestError.None, false, true, false, 200).Delta);
            Assert.AreEqual(PackingSlipAudit.MinReward + PackingSlipAudit.MinSignatureBonus,
                PackingSlipAudit.Judge(ManifestError.None, true, false, true, 200).Delta, "the recipient's signature adds a bonus");
            Assert.AreEqual(-PackingSlipAudit.MinPenalty, PackingSlipAudit.Judge(ManifestError.None, false, true, true, 200).Delta, "but not to a bad job");
        }

        // Guards: economy.md §6, a request its asker's department pays for.
        [Test]
        public void ARequestChargedToADepartment_TakesItsMoneyOnApproval_AndNeedsTheAccessOfALockedPack()
        {
            StationBank bank = OpenBank();
            DepartmentBudget medical = bank.BudgetOf(Department.Medical);
            int cargo = _ledger.Balance;
            int held = medical.Balance;
            Assert.AreEqual(CargoRefusal.NoPackAccess,
                _ledger.TryRequest(_catalog.At(1), "Ada", 7, 10, out _, "guns", Department.Medical, new AccessMask(AccessLevel.Medical)));
            Assert.AreEqual(CargoRefusal.None, _ledger.TryRequest(_catalog.At(0), "Ada", 7, 10, out CargoOrder order, " out of <b>pills\n", Department.Medical));
            Assert.AreEqual("out of bpills", order.Reason, "No markup in a player's words");
            Assert.AreEqual(held, medical.Balance, "Nothing leaves before Cargo approves");

            Assert.AreEqual(CargoRefusal.None, _ledger.TryApprove(order.Id, "Cass", 9, true, 20));
            Assert.AreEqual(held - 200, medical.Balance);
            Assert.AreEqual(cargo, _ledger.Balance);
            StringAssert.Contains("charged to Medical", _ledger.Entries.Last().Text);
            CrateShipment crate = CrateShipment.Of(order, _catalog.At(0));
            Assert.IsTrue(crate.IsSecure(_catalog.At(0)), "Its crate locks");
            Assert.AreEqual(AccessLevel.Medical, crate.LockAccess(_catalog.At(0)), "and the department opens it");

            medical.Adjust(-medical.Balance);
            _ledger.TryRequest(_catalog.At(0), "Ada", 7, 30, out CargoOrder dear, null, Department.Medical);
            Assert.AreEqual(CargoRefusal.DepartmentCannotAfford, _ledger.TryApprove(dear.Id, "Cass", 9, true, 31));
        }

        // Guards: economy.md §6, a private purchase.
        [Test]
        public void APrivatePurchase_CostsATenthMore_WhichCargoKeeps_AndShipsAtOnce_LockedToItsBuyer()
        {
            StationBank bank = OpenBank();
            CrewRecordId ada = new(7);
            BankAccount account = bank.Open(ada, "Ada", Department.Medical, PayGrade.Head);
            int cargo = _ledger.Balance;
            int held = account.Balance;
            Assert.AreEqual(CargoRefusal.NoCard, _ledger.TryBuy(_catalog.At(0), default, AccessMask.None, 10, out _));
            Assert.AreEqual(CargoRefusal.NoAccount, _ledger.TryBuy(_catalog.At(0), new CrewRecordId(8), AccessMask.None, 10, out _));
            Assert.AreEqual(CargoRefusal.NoPackAccess, _ledger.TryBuy(_catalog.At(1), ada, AccessMask.None, 10, out _));
            Assert.AreEqual(CargoRefusal.AccountCannotAfford, _ledger.TryBuy(_catalog.At(1), ada, new AccessMask(AccessLevel.Security), 10, out _));
            Assert.AreEqual(held, account.Balance, "A refusal takes nothing");

            Assert.AreEqual(CargoRefusal.None, _ledger.TryBuy(_catalog.At(0), ada, AccessMask.None, 10, out CargoOrder order));
            Assert.AreEqual(held - 220, account.Balance);
            Assert.AreEqual(cargo + 20, _ledger.Balance);
            Assert.AreSame(order, _ledger.Tick(70).Single(), "It needs no approval");
            CrateShipment crate = CrateShipment.Of(order, _catalog.At(0));
            Assert.AreEqual((true, AccessLevel.None, ada), (crate.IsSecure(_catalog.At(0)), crate.LockAccess(_catalog.At(0)), crate.Opener));
        }

        // Guards: CGO5, a crate the technician orders for somebody reading and opening as the technician's.
        [Test]
        public void AnOrderForSomebodyElse_NamesThem_OpensForThem_AndWantsTheirSignature()
        {
            OpenBank().Open(new CrewRecordId(8), "Bob", Department.Medical, PayGrade.Crew);
            _ledger.TryOrder(_catalog.At(0), "Ada", 7, true, 10, out CargoOrder order, "bob");
            CrateShipment crate = CrateShipment.Of(order, _catalog.At(0));
            Assert.AreEqual(("Ada", "Bob", "Bob", "Bob", new CrewRecordId(8)),
                (crate.OrderedBy, crate.Recipient, crate.OpenerName, crate.SignedForBy, crate.Opener));
            StringAssert.Contains("by Ada for Bob", _ledger.Entries.Last().Text);

            _ledger.TryOrder(_catalog.At(0), "Ada", 7, true, 11, out CargoOrder bay, "the bar");
            crate = CrateShipment.Of(bay, _catalog.At(0));
            Assert.AreEqual(("the bar", "Ada", new CrewRecordId(7)), (crate.Recipient, crate.OpenerName, crate.Opener), "Nobody's name: the orderer opens it");

            _budget.Adjust(5000);
            _ledger.TryOrder(_catalog.At(1), "Ada", 7, true, 12, out CargoOrder guns, "Bob");
            Assert.IsTrue(CrateShipment.Of(guns, _catalog.At(1)).Opener.IsNone, "Cargo can't hand a department's crate to a friend");
        }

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
