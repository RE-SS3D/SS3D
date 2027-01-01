using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Cargo.Bounties;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Tests.EditMode
{
    // Guards: civilian bounties (cargo.md §7a): the shipped table is sound, a job is offered three of its own kind and waits before asking again, goods nobody can get aren't asked for, a patrol counts metres in its area only, a finished station bounty leaves the list, tops it up and closes its helpers' own, and the screen's report survives the wire · Not cheaper because: already the cheapest tier
    public class BountyTests
    {
        private const uint Holder = 7;

        private static BountyCatalog Shipped => DB.LoadAssetAtPath<BountyCatalog>("Assets/Content/Data/Cargo/BountyCatalog.asset");

        private static BountyBoard Board(int seed, bool aboard = true) => new(Shipped, new System.Random(seed), id => (0, id),
            () => new PatrolArea[] { new(3, "Hallway", 200), new(4, "Brig", 100) }, _ => aboard);

        [Test]
        public void ShippedTable_IsSound() => CollectionAssert.IsEmpty(Shipped.Validate());

        [Test]
        public void AJob_IsOfferedItsOwn_AndWaitsForOthers()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                BountyBoard board = Board(seed);
                Assert.IsTrue(board.TryOffer(Holder, "Engineer", 0, 0));
                IReadOnlyList<Bounty> choices = board.ChoicesOf(Holder);
                Assert.AreEqual(3, choices.Count);
                Assert.IsTrue(choices.All(choice => choice.Row.List is BountyList.Engineering or BountyList.Assistant));
                Assert.IsFalse(board.TryOffer(Holder, "Engineer", 299, 0), "Five minutes between them");
                Assert.IsTrue(board.TryPick(Holder, 1));
                Assert.IsTrue(board.TryOffer(Holder, "Engineer", 300, 0));
            }
        }

        [Test]
        public void GoodsThatAreNotAboard_AreNotAskedFor()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                BountyBoard board = Board(seed, aboard: false);
                HashSet<BountyList> drawn = new();
                while (board.Station.Count < 5 && board.TryAddToStation(drawn, mayBePriority: true))
                {
                }

                Assert.IsTrue(board.TryOffer(Holder, "Engineer", 0, 0));
                Assert.AreEqual((5, 3), (board.Station.Count, board.ChoicesOf(Holder).Count));
                Assert.IsFalse(board.Station.Concat(board.ChoicesOf(Holder)).Any(bounty => bounty.Row.FoundOnly));
            }
        }

        [Test]
        public void APatrol_CountsItsAreaOnly()
        {
            PatrolWalk walk = new(3, 50);
            for (int i = 0; i < 40; i++)
            {
                walk.Step(new Vector2Int(i, 0), inArea: i % 2 == 0);
            }

            Assert.AreEqual(20, walk.Walked, "Every other tile was somewhere else");
            for (int i = 100; i < 130; i++)
            {
                walk.Step(new Vector2Int(i, 0), inArea: true);
            }

            Assert.AreEqual(50, walk.Walked);
        }

        [Test]
        public void AFinishedStationBounty_LeavesTheList_AndClosesItsHelpersOwn()
        {
            // The first draw where a helper can pick for themselves what the station wants too.
            BountyBoard board = null;
            Bounty done = null;
            for (int seed = 0; seed < 300 && done == null; seed++)
            {
                board = Board(seed);
                HashSet<BountyList> drawn = new();
                while (board.Station.Count < 5 && board.TryAddToStation(drawn, mayBePriority: true))
                {
                }

                Assert.IsTrue(board.TryOffer(Holder, "Engineer", 0, 0));
                IReadOnlyList<Bounty> choices = board.ChoicesOf(Holder);
                int own = Enumerable.Range(0, choices.Count).Where(i => board.Station.Any(wanted => wanted.Row == choices[i].Row)).DefaultIfEmpty(-1).First();
                if (own >= 0)
                {
                    done = board.Station.First(wanted => wanted.Row == choices[own].Row);
                    Assert.IsTrue(board.TryPick(Holder, own));
                }
            }

            Assert.IsNotNull(done, "No draw had the same bounty on both lists");
            string ownName = board.CurrentOf(Holder).Name;
            done.Ship(Holder, done.Required);
            Assert.IsTrue(done.IsDone);
            List<(uint, string)> helpers = new();
            CollectionAssert.AreEqual(new[] { done }, board.FinishStation(helpers));
            CollectionAssert.AreEqual(new[] { (Holder, ownName) }, helpers);
            Assert.IsNull(board.CurrentOf(Holder), "The helper is done with theirs");
            Assert.AreEqual(1, board.Served);
            Assert.AreEqual(5, board.Station.Count, "Topped up");
            CollectionAssert.DoesNotContain(board.Station, done);
        }

        [Test]
        public void TheReport_SurvivesTheWire()
        {
            BountiesReport report = new() { HasPad = true, Status = "Sending...", Card = "Ana", Wait = 12, Served = 3, HasList = true };
            report.Station.Add(new BountiesReport.Offer { Name = "Bread", Quantity = "0/1", Reward = 400, Payout = 120, HighPriority = true, Progress = 2, Required = 5, Ready = 1 });
            report.Finished.Name = "Spears";
            report.Pad.Add(new BountiesReport.Good("Bread", 3, false, true));
            using MemoryStream stream = new();
            report.Write(new BinaryWriter(stream));
            stream.Position = 0;
            BountiesReport copy = BountiesReport.Read(new BinaryReader(stream));
            Assert.AreEqual(("Sending...", "Ana", 12, 3), (copy.Status, copy.Card, copy.Wait, copy.Served));
            Assert.AreEqual(("Bread", 400, 120, true), (copy.Station[0].Name, copy.Station[0].Reward, copy.Station[0].Payout, copy.Station[0].HighPriority));
            Assert.AreEqual((2, 5, 1, "Spears"), (copy.Station[0].Progress, copy.Station[0].Required, copy.Station[0].Ready, copy.Finished.Name));
            Assert.AreEqual(report.Pad, copy.Pad);
        }
    }
}
