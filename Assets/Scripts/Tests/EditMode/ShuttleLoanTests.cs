using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Loan;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Paper;
using UnityEditor;

namespace SS3D.Tests.EditMode
{
    /// <summary>CentCom's loans of the cargo shuttle as /tg/'s shuttle_loan event has them (cargo.md §6b).</summary>
    public sealed class ShuttleLoanTests
    {
        // Guards: tg parity, three a round, none before seven minutes and none for the same reason twice.
        [Test]
        public void CentComAsks_ThreeTimesARound_EachForAnotherReason()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                ShuttleLoan loan = new(new Random(seed));
                List<ShuttleLoanKind> asked = new();
                for (int second = 0; second < 4 * 3600; second++)
                {
                    if (loan.Tick(second) && loan.Offer != null)
                    {
                        Assert.GreaterOrEqual(second, ShuttleLoan.EarliestSeconds);
                        asked.Add(loan.Offer.Kind);
                    }
                }

                Assert.AreEqual(ShuttleLoan.MostInARound, asked.Count);
                CollectionAssert.AllItemsAreUnique(asked);
                Assert.AreEqual(-1, loan.SecondsLeft);
            }
        }

        [Test]
        public void AnOffer_ClosesUnanswered_ButNotOnceTheShuttleIsLent()
        {
            ShuttleLoan loan = new(new Random(1));
            Assert.IsFalse(loan.Lend(), "nobody asked");
            loan.Tick(100);
            Assert.IsTrue(loan.Hurry(ShuttleLoanKind.Bomb));
            Assert.IsFalse(loan.Tick(100));
            Assert.IsTrue(loan.Tick(101));
            Assert.AreEqual(ShuttleLoanKind.Bomb, loan.Offer.Kind);
            Assert.IsFalse(loan.Hurry(null), "one at a time");
            Assert.IsTrue(loan.Tick(101 + ShuttleLoan.OpenSeconds));
            Assert.IsNull(loan.Offer);

            loan.Hurry(ShuttleLoanKind.Paperwork);
            loan.Tick(2000);
            Assert.IsTrue(loan.Lend());
            Assert.IsFalse(loan.Lend());
            Assert.IsFalse(loan.Tick(2000 + (2 * ShuttleLoan.OpenSeconds)));
            Assert.IsTrue(loan.IsLent);
            loan.Return();
            Assert.IsNull(loan.Offer);
            Assert.GreaterOrEqual(loan.SecondsLeft, ShuttleLoan.PauseSeconds);
        }

        [Test]
        public void ALoan_TakesFiveMinutes_AndOnlyFromCentCom()
        {
            CargoShuttleClock clock = new();
            Assert.IsTrue(clock.Lend(ShuttleLoan.TripSeconds));
            Assert.AreEqual((CargoShuttlePlace.ToStation, 300f), (clock.Place, clock.SecondsToArrival));
            Assert.AreEqual(300f, clock.TripSeconds, "what a console measures how far it has come by");
            Assert.IsFalse(clock.Lend(ShuttleLoan.TripSeconds));
            Assert.IsTrue(clock.Tick(300f));
            Assert.AreEqual(CargoShuttlePlace.Station, clock.Place);
            Assert.IsFalse(clock.Lend(ShuttleLoan.TripSeconds));
            Assert.IsTrue(clock.Send());
            Assert.AreEqual(CargoShuttleClock.TransitSeconds, clock.TripSeconds, "the way back is the usual minute");
        }

        // Guards: a renamed stamp flag or pack that would leave paperwork nobody can stamp, or a resupply without its crates.
        [Test]
        public void EveryDocument_HasAStamp_AndEveryResupplyCrateIsInTheCatalog()
        {
            HashSet<string> flags = PaperSettings.Get().Stamps.Select(stamp => stamp.Flag).ToHashSet();
            SupplyCatalog catalog = AssetDatabase.LoadAssetAtPath<SupplyCatalog>("Assets/Content/Data/Cargo/SupplyCatalog.asset");
            CollectionAssert.IsSubsetOf(CentComPaperwork.Documents.Select(document => document.Flag), flags);
            CollectionAssert.AllItemsAreUnique(CentComPaperwork.Documents.Select(document => document.Flag));
            foreach (string id in ShuttleLoanCargo.Resupply)
            {
                Assert.IsNotNull(catalog.At(catalog.IndexOf(id)), id);
            }

            for (int i = 0; i < CentComPaperwork.Documents.Length; i++)
            {
                List<CanvasOp> page = CentComPaperwork.Build(i, 0);
                Assert.Less(page.Sum(op => op.Text?.Length ?? 0), CanvasLimits.MaxCharsPerSide / 2, "room is left to write");
            }
        }

        // Guards: tg parity, a fine the budget can't pay takes nothing.
        [Test]
        public void Paperwork_PaysStamped_AndCostsAsMuchWithout()
        {
            Assert.AreEqual(600, CentComPaperwork.PayFor(true));
            Assert.AreEqual(-600, CentComPaperwork.PayFor(false));
            CargoLedger ledger = new();
            Assert.AreEqual(0, ledger.PostCentCom(0, "Paperwork", -600));
        }
    }
}
