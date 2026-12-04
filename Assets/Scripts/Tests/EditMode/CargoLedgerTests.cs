using System.Linq;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cargo;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    // Guards: the cargo budget's rules (cargo.md §2–§4) and the packing-slip audit: under-threshold orders pay at once, over-threshold ones wait for an authorised approval and deduct only then, a denial costs nothing, every credit that moves is a ledger line, stipends post on schedule as their own lines, and approved orders fall due after the delivery delay · Not cheaper because: already the cheapest tier (plain C#, no scene)
    public class CargoLedgerTests
    {
        private SupplyCatalog _catalog;
        private CargoLedger _ledger;
        private int _round = 1;

        [SetUp]
        public void SetUp()
        {
            _catalog = SupplyCatalog.Create(
                new[] { "Medical", "Security" },
                new[]
                {
                    SupplyPack.Create("medical", "Medical", "Medical resupply", 200, new[] { Item("Medkit"), Item("Medkit"), Item("HealthScanner") }),
                    SupplyPack.Create("armor", "Security", "Armor plates", 900, new[] { Item("ArmorVest") }, SS3D.Systems.IdAccess.AccessLevel.Security),
                },
                startingBudget: 1000, approvalThreshold: 500, stipend: 150, stipendIntervalSeconds: 300, deliverySeconds: 60);
            _ledger = new CargoLedger();
            _ledger.Sync(_round, _catalog);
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
        public void UnderThreshold_PaysAtOnce_AndFallsDueAfterTheDelay()
        {
            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(0), "Ada", 10, out CargoOrder order));
            Assert.AreEqual(CargoOrderState.Approved, order.State);
            Assert.AreEqual(800, _ledger.Balance);
            Assert.AreEqual(-200, _ledger.Entries.Last().Delta, "The order is its own ledger line");
            Assert.AreEqual(800, _ledger.Entries.Last().BalanceAfter);

            Assert.IsEmpty(_ledger.Tick(69), "Not due before the delivery delay");
            Assert.AreSame(order, _ledger.Tick(70).Single(), "Due once the delay has passed");

            _ledger.MarkDelivered(order, 70);
            Assert.AreEqual(CargoOrderState.Delivered, order.State);
            Assert.IsEmpty(_ledger.Tick(71), "A delivered order isn't due again");
        }

        [Test]
        public void OverThreshold_WaitsForApproval_AndDeductsOnlyWhenApproved()
        {
            Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(1), "Ada", 10, out CargoOrder order));
            Assert.AreEqual(CargoOrderState.Pending, order.State);
            Assert.AreEqual(1000, _ledger.Balance, "Nothing is deducted while it's pending");
            Assert.AreEqual(0, _ledger.Entries.Last().Delta, "The pending order is logged but moves nothing");
            Assert.IsEmpty(_ledger.Tick(250), "A pending order never ships");

            Assert.AreEqual(CargoRefusal.NoAuthority, _ledger.TryApprove(order.Id, "Bob", false, 20));
            Assert.AreEqual(CargoOrderState.Pending, order.State);

            Assert.AreEqual(CargoRefusal.None, _ledger.TryApprove(order.Id, "Cass", true, 20));
            Assert.AreEqual(CargoOrderState.Approved, order.State);
            Assert.AreEqual("Cass", order.DecidedBy);
            Assert.AreEqual(100, _ledger.Balance);
            StringAssert.Contains("approved by Cass", _ledger.Entries.Last().Text);
            Assert.AreEqual(CargoRefusal.NotPending, _ledger.TryApprove(order.Id, "Cass", true, 21), "Only once");
        }

        [Test]
        public void Denied_CostsNothing()
        {
            _ledger.TryOrder(_catalog.At(1), "Ada", 10, out CargoOrder order);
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
                Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(0), "Ada", 10, out _));
            }

            Assert.AreEqual(0, _ledger.Balance);
            Assert.AreEqual(CargoRefusal.CannotAfford, _ledger.TryOrder(_catalog.At(0), "Ada", 11, out CargoOrder refused));
            Assert.IsNull(refused);

            _ledger.TryOrder(_catalog.At(1), "Ada", 12, out CargoOrder pending);
            Assert.AreEqual(CargoRefusal.CannotAfford, _ledger.TryApprove(pending.Id, "Cass", true, 13), "Approval checks the budget too");
            Assert.AreEqual(CargoOrderState.Pending, pending.State);
        }

        [Test]
        public void Stipends_PostAsTheirOwnLines_StampedWhenDue()
        {
            _ledger.Tick(299);
            Assert.AreEqual(0, _ledger.Entries.Count);

            _ledger.Tick(905);
            Assert.AreEqual(3, _ledger.Entries.Count, "Three stipends fell due by 905 s");
            CollectionAssert.AreEqual(new[] { 300, 600, 900 }, _ledger.Entries.Select(e => e.RoundSeconds).ToArray());
            Assert.IsTrue(_ledger.Entries.All(e => e.Kind == CargoLedgerKind.Stipend && e.Delta == 150));
            Assert.AreEqual(1450, _ledger.Balance);

            _ledger.Tick(905);
            Assert.AreEqual(3, _ledger.Entries.Count, "Ticking again posts nothing twice");
        }

        [Test]
        public void NewRound_StartsOver()
        {
            _ledger.TryOrder(_catalog.At(0), "Ada", 10, out _);
            _ledger.Sync(_round, _catalog);
            Assert.AreEqual(800, _ledger.Balance, "Same round keeps the books");

            _ledger.Sync(_round + 1, _catalog);
            Assert.AreEqual(1000, _ledger.Balance);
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
            _ledger.TryOrder(_catalog.At(0), "Ada", 10, out CargoOrder good);
            _ledger.TryOrder(_catalog.At(0), "Ada", 11, out CargoOrder bad);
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
                Assert.AreEqual(CargoRefusal.None, _ledger.TryOrder(_catalog.At(0), "Ada", 10 + i, out last));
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

        private static ObjectAssetReference Item(string name)
        {
            ObjectAssetReference reference = ScriptableObject.CreateInstance<ObjectAssetReference>();
            reference.name = name;
            reference.Id = name;
            return reference;
        }
    }
}
