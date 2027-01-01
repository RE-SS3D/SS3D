using System;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Cargo;
using SS3D.Systems.IdAccess;
using SS3D.Tests;
using SS3D.UI.MachineInterface;

namespace EditorTests
{
    /// <summary>
    /// The supply ordering console's client side (cargo.md §2–§4): the snapshot round trip with its caps, and the
    /// mapper that turns a snapshot into the rows the panel draws.
    /// </summary>
    public class CargoConsoleTests : EditModeTest
    {
        private static CargoConsoleSnapshot RoundTrip(CargoConsoleSnapshot original)
        {
            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteCargoConsoleSnapshot(original);
            ArraySegment<byte> segment = writer.GetArraySegment();
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            CargoConsoleSnapshot copy = reader.ReadCargoConsoleSnapshot();
            reader.Store();
            writer.Store();
            return copy;
        }

        [Test]
        public void Serializer_RoundTrips()
        {
            CargoConsoleSnapshot original = new()
            {
                MachineObjectId = 42,
                InterfaceId = MachineInterfaceIds.CargoConsole,
                ModelLabel = "NT-SUP",
                LocationLabel = "Cargo Bay — Supply Ordering Console",
                Balance = 1250,
                ApprovalAccess = "Cargo",
                Powered = true,
                MayOrder = true,
                PayingDepartment = (byte)Department.Medical,
                DepartmentBalance = 4999,
                Funds = 275,
                Categories = new[] { "Medical", "Security" },
                Packs = new[]
                {
                    new CargoPackSnapshot
                    {
                        Name = "Medkit crate", Category = "Medical", Cost = 300, Description = "Patches and pills",
                        Manifest = "2× Medkit", LockedTo = string.Empty,
                    },
                    new CargoPackSnapshot
                    {
                        Name = "Riot gear", Category = "Security", Cost = 900, Description = "Shields",
                        Manifest = "4× Riot shield", LockedTo = "Security",
                    },
                },
                Orders = new[]
                {
                    new CargoOrderSnapshot
                    {
                        Id = 3, PackName = "Riot gear", Cost = 900, OrderedBy = "Ada", State = (byte)CargoOrderState.Approved,
                        DecidedBy = "Captain Bo", ArrivesInSeconds = 45, PaidBy = "Medical budget", Note = "out of pills",
                    },
                },
                Ledger = new[]
                {
                    new CargoLedgerSnapshot
                    {
                        Number = 7, RoundSeconds = 872, Kind = (byte)CargoLedgerKind.Approved, Text = "Order #3", Delta = -900,
                        BalanceAfter = 350,
                    },
                },
                ExportPads = 4,
                Exports = new[] { new CargoExportSnapshot { Name = "steel sheets", Amount = 30, Credits = 150 } },
                ExportTotal = 150,
                ExportsLeft = 2,
                ExportsBlocked = true,
                RefusalSequence = 3,
                RefusalText = "Insufficient funds in the station budget.",
                NoticeSequence = 5,
                NoticeText = "Order #3 approved.",
            };

            CargoConsoleSnapshot copy = RoundTrip(original);

            Assert.AreEqual(original.MachineObjectId, copy.MachineObjectId);
            Assert.AreEqual(original.InterfaceId, copy.InterfaceId);
            Assert.AreEqual(original.ModelLabel, copy.ModelLabel);
            Assert.AreEqual(original.LocationLabel, copy.LocationLabel);
            Assert.AreEqual(1250, copy.Balance);
            Assert.AreEqual("Cargo", copy.ApprovalAccess);
            Assert.IsTrue(copy.Powered);
            Assert.AreEqual((true, (byte)Department.Medical, 4999, 275), (copy.MayOrder, copy.PayingDepartment, copy.DepartmentBalance, copy.Funds));
            CollectionAssert.AreEqual(original.Categories, copy.Categories);

            Assert.AreEqual(2, copy.Packs.Length);
            Assert.AreEqual("Medkit crate", copy.Packs[0].Name);
            Assert.AreEqual("Medical", copy.Packs[0].Category);
            Assert.AreEqual(300, copy.Packs[0].Cost);
            Assert.AreEqual("2× Medkit", copy.Packs[0].Manifest);
            Assert.AreEqual("Security", copy.Packs[1].LockedTo);

            Assert.AreEqual(1, copy.Orders.Length);
            Assert.AreEqual(3, copy.Orders[0].Id);
            Assert.AreEqual("Riot gear", copy.Orders[0].PackName);
            Assert.AreEqual(900, copy.Orders[0].Cost);
            Assert.AreEqual("Ada", copy.Orders[0].OrderedBy);
            Assert.AreEqual((byte)CargoOrderState.Approved, copy.Orders[0].State);
            Assert.AreEqual("Captain Bo", copy.Orders[0].DecidedBy);
            Assert.AreEqual(45, copy.Orders[0].ArrivesInSeconds);
            Assert.AreEqual(("Medical budget", "out of pills"), (copy.Orders[0].PaidBy, copy.Orders[0].Note));

            Assert.AreEqual(1, copy.Ledger.Length);
            Assert.AreEqual(7, copy.Ledger[0].Number);
            Assert.AreEqual(872, copy.Ledger[0].RoundSeconds);
            Assert.AreEqual((byte)CargoLedgerKind.Approved, copy.Ledger[0].Kind);
            Assert.AreEqual("Order #3", copy.Ledger[0].Text);
            Assert.AreEqual(-900, copy.Ledger[0].Delta);
            Assert.AreEqual(350, copy.Ledger[0].BalanceAfter);

            Assert.AreEqual(4, copy.ExportPads);
            Assert.AreEqual(1, copy.Exports.Length);
            Assert.AreEqual("steel sheets", copy.Exports[0].Name);
            Assert.AreEqual(30, copy.Exports[0].Amount);
            Assert.AreEqual(150, copy.Exports[0].Credits);
            Assert.AreEqual(150, copy.ExportTotal);
            Assert.AreEqual(2, copy.ExportsLeft);
            Assert.IsTrue(copy.ExportsBlocked);

            Assert.AreEqual(3, copy.RefusalSequence);
            Assert.AreEqual(original.RefusalText, copy.RefusalText);
            Assert.AreEqual(5, copy.NoticeSequence);
            Assert.AreEqual(original.NoticeText, copy.NoticeText);
        }

        [Test]
        public void Serializer_RoundTripsAnEmptyConsole()
        {
            CargoConsoleSnapshot copy = RoundTrip(new CargoConsoleSnapshot { InterfaceId = MachineInterfaceIds.CargoConsole });

            Assert.AreEqual(0, copy.Categories.Length);
            Assert.AreEqual(0, copy.Packs.Length);
            Assert.AreEqual(0, copy.Exports.Length);
            Assert.AreEqual(0, copy.Orders.Length);
            Assert.AreEqual(0, copy.Ledger.Length);
        }

        // The orders and ledger are listed oldest first, so a long round trims the front and keeps the newest.
        [Test]
        public void Serializer_CapsOrders_KeepingTheNewest()
        {
            int total = CargoConsoleSnapshot.MaxOrders + 6;
            CargoOrderSnapshot[] orders = new CargoOrderSnapshot[total];
            for (int i = 0; i < total; i++)
            {
                orders[i] = new CargoOrderSnapshot { Id = i + 1, PackName = "Pack " + (i + 1) };
            }

            CargoConsoleSnapshot copy = RoundTrip(new CargoConsoleSnapshot { Orders = orders });

            Assert.AreEqual(CargoConsoleSnapshot.MaxOrders, copy.Orders.Length);
            Assert.AreEqual(7, copy.Orders[0].Id, "The six oldest orders are dropped");
            Assert.AreEqual(total, copy.Orders[copy.Orders.Length - 1].Id, "The newest order is kept");
        }

        [Test]
        public void Serializer_CapsLedger_KeepingTheNewest()
        {
            int total = CargoConsoleSnapshot.MaxLedgerEntries + 45;
            CargoLedgerSnapshot[] ledger = new CargoLedgerSnapshot[total];
            for (int i = 0; i < total; i++)
            {
                ledger[i] = new CargoLedgerSnapshot { Number = i + 1, Text = "Line " + (i + 1), BalanceAfter = i };
            }

            CargoConsoleSnapshot copy = RoundTrip(new CargoConsoleSnapshot { Ledger = ledger });

            Assert.AreEqual(CargoConsoleSnapshot.MaxLedgerEntries, copy.Ledger.Length);
            Assert.AreEqual(46, copy.Ledger[0].Number, "The 45 oldest lines are dropped");
            Assert.AreEqual("Line 46", copy.Ledger[0].Text);
            Assert.AreEqual(total, copy.Ledger[copy.Ledger.Length - 1].Number, "The newest line is kept");
            Assert.AreEqual(total - 1, copy.Ledger[copy.Ledger.Length - 1].BalanceAfter);
        }

        [Test]
        public void Serializer_CapsPacksAndCategories_KeepingTheFirst()
        {
            string[] categories = new string[CargoConsoleSnapshot.MaxCategories + 3];
            for (int i = 0; i < categories.Length; i++)
            {
                categories[i] = "Category " + i;
            }

            CargoPackSnapshot[] packs = new CargoPackSnapshot[CargoConsoleSnapshot.MaxPacks + 5];
            for (int i = 0; i < packs.Length; i++)
            {
                packs[i] = new CargoPackSnapshot { Name = "Pack " + i };
            }

            CargoConsoleSnapshot copy = RoundTrip(new CargoConsoleSnapshot { Categories = categories, Packs = packs });

            // Pack indices are what Order sends, so the catalog is cut from the end, never the front.
            Assert.AreEqual(CargoConsoleSnapshot.MaxCategories, copy.Categories.Length);
            Assert.AreEqual("Category 0", copy.Categories[0]);
            Assert.AreEqual(CargoConsoleSnapshot.MaxPacks, copy.Packs.Length);
            Assert.AreEqual("Pack 0", copy.Packs[0].Name);
            Assert.AreEqual("Pack " + (CargoConsoleSnapshot.MaxPacks - 1), copy.Packs[copy.Packs.Length - 1].Name);
        }

        [Test]
        public void Mapper_ListsOrdersAndLedgerNewestFirst()
        {
            CargoConsoleSnapshot snapshot = new()
            {
                Orders = new[]
                {
                    new CargoOrderSnapshot { Id = 1, PackName = "A", State = (byte)CargoOrderState.Delivered },
                    new CargoOrderSnapshot { Id = 2, PackName = "B", State = (byte)CargoOrderState.Denied, DecidedBy = "Bo" },
                    new CargoOrderSnapshot { Id = 3, PackName = "C", State = (byte)CargoOrderState.Pending },
                },
                Ledger = new[]
                {
                    new CargoLedgerSnapshot { Number = 1, Text = "first" },
                    new CargoLedgerSnapshot { Number = 2, Text = "second" },
                },
            };

            CargoConsoleViewModel model = CargoConsoleSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual(3, model.Orders.Count);
            Assert.AreEqual(3, model.Orders[0].Id, "Newest order first");
            Assert.AreEqual(1, model.Orders[2].Id);
            Assert.AreEqual("Pending", model.Orders[0].StateLabel);
            Assert.AreEqual("Denied", model.Orders[1].StateLabel);
            Assert.AreEqual("Bo", model.Orders[1].DecidedBy);
            Assert.AreEqual("Delivered", model.Orders[2].StateLabel);
            Assert.AreEqual(1, model.PendingOrderCount);
            Assert.IsTrue(model.Orders[0].IsPending);
            Assert.IsFalse(model.Orders[1].IsPending);

            Assert.AreEqual(2, model.Ledger.Count);
            Assert.AreEqual(2, model.Ledger[0].Number, "Newest ledger line first");
            Assert.AreEqual("first", model.Ledger[1].Text);
        }

        [Test]
        public void Mapper_ShowsArrivalOnlyForApprovedOrders()
        {
            CargoConsoleSnapshot snapshot = new()
            {
                Orders = new[]
                {
                    new CargoOrderSnapshot { Id = 1, State = (byte)CargoOrderState.Approved, ArrivesInSeconds = 30 },
                    new CargoOrderSnapshot { Id = 2, State = (byte)CargoOrderState.Delivered, ArrivesInSeconds = 30 },
                },
            };

            CargoConsoleViewModel model = CargoConsoleSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual(0, model.Orders[0].ArrivesInSeconds, "Delivered: nothing left to wait for");
            Assert.AreEqual(30, model.Orders[1].ArrivesInSeconds);
            Assert.IsTrue(model.Orders[1].IsApproved);
        }

        [Test]
        public void Mapper_FormatsLedgerClockAndDelta()
        {
            CargoConsoleSnapshot snapshot = new()
            {
                Ledger = new[]
                {
                    new CargoLedgerSnapshot { Number = 1, RoundSeconds = 872, Kind = (byte)CargoLedgerKind.Grant, Delta = 250, BalanceAfter = 1250 },
                    new CargoLedgerSnapshot { Number = 2, RoundSeconds = 65, Kind = (byte)CargoLedgerKind.Approved, Delta = -300, BalanceAfter = 950 },
                    new CargoLedgerSnapshot { Number = 3, RoundSeconds = 7, Kind = (byte)CargoLedgerKind.Order, Delta = 0, BalanceAfter = 950 },
                },
            };

            CargoConsoleViewModel model = CargoConsoleSnapshotMapper.ToViewModel(snapshot);

            // Newest first: 3, 2, 1.
            Assert.AreEqual("00:07", model.Ledger[0].Time);
            Assert.AreEqual("0", model.Ledger[0].DeltaText);
            Assert.AreEqual("01:05", model.Ledger[1].Time);
            Assert.AreEqual("-300", model.Ledger[1].DeltaText);
            Assert.AreEqual(CargoLedgerKind.Approved, model.Ledger[1].Kind);
            Assert.AreEqual("14:32", model.Ledger[2].Time);
            Assert.AreEqual("+250", model.Ledger[2].DeltaText);
            Assert.AreEqual(1250, model.Ledger[2].BalanceAfter);

            Assert.AreEqual("00:00", CargoConsoleSnapshotMapper.FormatClock(-4));
            Assert.AreEqual("100:05", CargoConsoleSnapshotMapper.FormatClock((100 * 60) + 5), "Minutes keep counting past an hour");
        }

        [Test]
        public void Mapper_MarksAffordability_AndKeepsPackIndices()
        {
            CargoConsoleSnapshot snapshot = new()
            {
                Balance = 400,
                PayingDepartment = (byte)Department.Medical,
                DepartmentBalance = 500,
                Funds = 329,
                Categories = new[] { "Medical", "Security" },
                Packs = new[]
                {
                    new CargoPackSnapshot { Name = "Cheap", Category = "Medical", Cost = 300 },
                    new CargoPackSnapshot { Name = "Dear", Category = "Medical", Cost = 450 },
                    new CargoPackSnapshot { Name = "Riot gear", Category = "Security", Cost = 900, LockedTo = "Security" },
                },
            };

            CargoConsoleViewModel model = CargoConsoleSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual(3, model.Packs.Count);
            Assert.AreEqual(0, model.Packs[0].Index);
            Assert.AreEqual(2, model.Packs[2].Index, "Order sends the snapshot index, which matches the catalog");
            Assert.IsTrue(model.IsAffordable(model.Packs[0], CargoPayer.Cargo));
            Assert.IsFalse(model.IsAffordable(model.Packs[1], CargoPayer.Cargo), "Over the budget");
            Assert.IsTrue(model.IsAffordable(model.Packs[1], CargoPayer.Department), "but not over the department's");
            Assert.AreEqual(330, CargoConsoleViewModel.PriceOf(model.Packs[0], CargoPayer.Account));
            Assert.IsFalse(model.IsAffordable(model.Packs[0], CargoPayer.Account), "A private purchase costs more");
            Assert.IsFalse(model.Packs[1].IsLocked);
            Assert.IsTrue(model.Packs[2].IsLocked);
            Assert.AreEqual("Locked: Security", model.Packs[2].LockBadge);
        }

        [Test]
        public void Mapper_AddsACategoryTabForPacksTheListForgot()
        {
            CargoConsoleSnapshot snapshot = new()
            {
                Categories = new[] { "Medical" },
                Packs = new[]
                {
                    new CargoPackSnapshot { Name = "A", Category = "Medical" },
                    new CargoPackSnapshot { Name = "B", Category = "Engineering" },
                    new CargoPackSnapshot { Name = "C", Category = "Engineering" },
                },
            };

            CargoConsoleViewModel model = CargoConsoleSnapshotMapper.ToViewModel(snapshot);

            CollectionAssert.AreEqual(new[] { "Medical", "Engineering" }, model.Categories);
        }

        [Test]
        public void Mapper_WritesTheApprovalRule()
        {
            CargoConsoleViewModel named = CargoConsoleSnapshotMapper.ToViewModel(
                new CargoConsoleSnapshot { ApprovalAccess = "Cargo" });
            CargoConsoleViewModel unnamed = CargoConsoleSnapshotMapper.ToViewModel(
                new CargoConsoleSnapshot { ApprovalAccess = "None" });

            Assert.AreEqual("A Cargo ID orders at once. Anyone else's order waits for Cargo's approval.", named.ApprovalRule);
            Assert.AreEqual(string.Empty, unnamed.ApprovalRule);
        }

        [Test]
        public void Mapper_CarriesHeaderPowerAndOneShotSequences()
        {
            CargoConsoleSnapshot snapshot = new()
            {
                ModelLabel = "NT-SUP",
                LocationLabel = "Cargo Bay — Supply Ordering Console",
                Balance = 77,
                Powered = false,
                RefusalSequence = 2,
                RefusalText = "The console has no power.",
                NoticeSequence = 4,
                NoticeText = "Order #1 placed.",
            };

            CargoConsoleViewModel model = CargoConsoleSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual("NT-SUP", model.ModelLabel);
            Assert.AreEqual("Cargo Bay — Supply Ordering Console", model.LocationLabel);
            Assert.AreEqual(77, model.Balance);
            Assert.IsFalse(model.Powered);
            Assert.AreEqual(2, model.RefusalSequence);
            Assert.AreEqual("The console has no power.", model.RefusalText);
            Assert.AreEqual(4, model.NoticeSequence);
            Assert.AreEqual("Order #1 placed.", model.NoticeText);
        }

        [Test]
        public void Mapper_ToleratesAnEmptySnapshot()
        {
            CargoConsoleViewModel model = CargoConsoleSnapshotMapper.ToViewModel(default);

            Assert.IsEmpty(model.Packs);
            Assert.IsEmpty(model.Orders);
            Assert.IsEmpty(model.Ledger);
            Assert.IsEmpty(model.Categories);
            Assert.AreEqual(0, model.PendingOrderCount);
            Assert.AreEqual(string.Empty, model.RefusalText);
        }
    }
}
