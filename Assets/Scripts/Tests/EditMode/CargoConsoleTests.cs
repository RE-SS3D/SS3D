using System.IO;
using NUnit.Framework;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.IdAccess;
using SS3D.Tests;

namespace EditorTests
{
    /// <summary>What the Supply app's screen is sent (cargo.md §2–§4): it arrives whole, and orders alike share a line.</summary>
    public class CargoConsoleTests : EditModeTest
    {
        private static SupplyRequestsReport RoundTrip(SupplyRequestsReport sent)
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream);
            sent.Write(writer);
            stream.Position = 0;
            using BinaryReader reader = new(stream);
            SupplyRequestsReport got = SupplyRequestsReport.Read(reader);
            Assert.AreEqual(stream.Length, stream.Position);
            return got;
        }

        [Test]
        public void TheShop_ArrivesWhole()
        {
            SupplyRequestsReport sent = new()
            {
                Card = "Ana Lima", Answer = "No", IsRefusal = true, Answers = 4, Department = Department.Medical, Funds = 275,
                ShuttlePlace = CargoShuttlePlace.ToStation, ShuttleSeconds = 42, ShuttleTripSeconds = 180, CentComMessage = "+200 credits: Received 1 crate.",
            };
            sent.Packs.Add(new SupplyRequestsReport.Pack
            {
                Id = "riot", Category = "Security", Name = "Riot gear", Cost = 900, Description = "Shields", Contents = "Riot shield ×4",
                LockedTo = "Security", IsGoody = true, Coupon = 15,
            });
            sent.Orders.Add((3, "Riot gear", 990, CargoOrderState.Shipped, 42));

            SupplyRequestsReport got = RoundTrip(sent);

            Assert.AreEqual((sent.Card, sent.Answer, sent.IsRefusal, sent.Answers, sent.Department, sent.Funds),
                (got.Card, got.Answer, got.IsRefusal, got.Answers, got.Department, got.Funds));
            Assert.AreEqual((sent.ShuttlePlace, sent.ShuttleSeconds, sent.CentComMessage), (got.ShuttlePlace, got.ShuttleSeconds, got.CentComMessage));
            Assert.AreEqual(180, got.ShuttleTripSeconds, "or a screen opened halfway shows the shuttle at the start");
            SupplyRequestsReport.Pack pack = got.Packs[0];
            Assert.AreEqual(("riot", "Security", "Riot gear", 900), (pack.Id, pack.Category, pack.Name, pack.Cost));
            Assert.AreEqual(("Shields", "Riot shield ×4", "Security", true, 15), (pack.Description, pack.Contents, pack.LockedTo, pack.IsGoody, pack.Coupon));
            CollectionAssert.AreEqual(sent.Orders, got.Orders);
            Assert.IsNull(got.Desk, "Only for whoever may order at once");
        }

        // Guards: a long round's ledger outgrows its count on the wire, and everything after it is read as rubbish.
        [Test]
        public void TheDesk_ArrivesWhole_WithTheNewestOfALongLedger()
        {
            SupplyDeskReport desk = new() { Balance = 1250, IsConsole = true, Department = Department.Medical };
            desk.Cart.Add(new SupplyDeskReport.Line { Id = 2, Amount = 3, Name = "A", Price = 200, By = "Ada", TakesMore = true });
            desk.Cart.Add(new SupplyDeskReport.Line { Id = 3, Amount = 2, Name = "D", Price = 150, PaidBy = "Medical budget" });
            desk.Requests.Add(new SupplyDeskReport.Line { Id = 5, Amount = 1, Name = "B", PaidBy = "Medical budget", Reason = "out of pills" });
            desk.Aboard.Add(new SupplyDeskReport.Line { Id = 9, Amount = 300, Name = "C", IsDepartments = true });
            for (int i = 0; i < 300; i++)
            {
                desk.Entries.Add((300 - i, "Line", -i));
            }

            SupplyDeskReport got = RoundTrip(new SupplyRequestsReport { Card = "Ada", Desk = desk }).Desk;

            Assert.AreEqual((1250, true, Department.Medical), (got.Balance, got.IsConsole, got.Department));
            Assert.AreEqual(300, got.CartCost, "Only what its own budget pays");
            Assert.AreEqual((2, 3, "A", 200, "Ada", true), (got.Cart[0].Id, got.Cart[0].Amount, got.Cart[0].Name, got.Cart[0].Price, got.Cart[0].By, got.Cart[0].TakesMore));
            Assert.AreEqual(("B", "Medical budget", "out of pills"), (got.Requests[0].Name, got.Requests[0].PaidBy, got.Requests[0].Reason));
            Assert.AreEqual((300, true), (got.Aboard[0].Amount, got.Aboard[0].IsDepartments));
            Assert.AreEqual(SupplyDeskReport.MaxEntries, got.Entries.Count);
            Assert.AreEqual((300, "Line", 0), got.Entries[0], "The newest is first, and stays");
        }

        // Guards: what was taken out of the cart stays on the list, or orders that differ share a line.
        [Test]
        public void Lines_AreOfOneState_ThoseAlikeTogether()
        {
            CargoOrder Order(int id, CargoOrderState state, string by = "Ada") =>
                new() { Id = id, PackId = "a", PackName = "A", Price = 200, OrderedBy = by, State = state };
            CargoOrder[] orders =
            {
                Order(1, CargoOrderState.Pending), Order(2, CargoOrderState.Approved), Order(3, CargoOrderState.Approved),
                Order(4, CargoOrderState.Approved, "Bo"), Order(5, CargoOrderState.Denied), Order(6, CargoOrderState.Cancelled),
            };

            CollectionAssert.AreEqual(new[] { (2, 2), (4, 1) }, CargoOrderLines.Of(orders, CargoOrderState.Approved).ConvertAll(line => (line.Id, line.Amount)));
            CollectionAssert.AreEqual(new[] { (1, 1) }, CargoOrderLines.Of(orders, CargoOrderState.Pending).ConvertAll(line => (line.Id, line.Amount)));
        }
    }
}
