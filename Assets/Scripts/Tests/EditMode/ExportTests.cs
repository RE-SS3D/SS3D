using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet.Object.Synchronizing;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cargo;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.MachineInterface;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Tests.EditMode
{
    // Guards: the export market (cargo.md §7): each sale lowers its own price and time brings it back, a new round starts at full prices, a quote leaves the market alone, a sale is one ledger line per kind of thing with the crew's cut kept out of the budget, the shipped prices are sound and fit the screen, and no supply pack can be ordered and sold straight back at a profit · Not cheaper because: already the cheapest tier; the audit reads the shipped prefabs, with no scene
    public class ExportTests
    {
        private const string PricesPath = "Assets/Content/Data/Cargo/ExportCatalog.asset";
        private const string PacksPath = "Assets/Content/Data/Cargo/SupplyCatalog.asset";

        private static ExportRow Row(string id, float price, float drop) => ExportRow.Create(id, id, ExportMeasure.Each, price, null, drop);

        [Test]
        public void EachSaleLowersThePrice_AndTimeBringsItBack()
        {
            ExportMarket market = new();
            ExportRow vests = Row("vests", 100f, 0.05f);
            ExportRow crates = Row("crates", 200f, 0f);
            market.Sync(1, 0);
            market.Sold(vests, 4);
            market.Sold(crates, 40);
            Assert.AreEqual(0.8f, market.ShareOf(vests), 0.001f, "A twentieth off for each");
            Assert.AreEqual(1f, market.ShareOf(crates), "Crates never lose their price");

            market.Sync(1, 60);
            Assert.AreEqual(0.9f, market.ShareOf(vests), 0.001f, "A tenth comes back each minute");
            market.Sync(1, 600);
            Assert.AreEqual(1f, market.ShareOf(vests), "never past the full price");

            market.Sold(vests, 50);
            Assert.AreEqual(0f, market.ShareOf(vests), "nor below nothing");
            market.Sync(2, 0);
            Assert.AreEqual(1f, market.ShareOf(vests), "A new round, a fresh market");
        }

        [Test]
        public void AQuote_LeavesTheMarketAlone()
        {
            ExportMarket market = new();
            ExportRow vests = Row("vests", 100f, 0.05f);
            market.Sync(1, 0);
            market.Copy().Sold(vests, 10);
            Assert.AreEqual(1f, market.ShareOf(vests));
        }

        [Test]
        public void ASale_IsALedgerLine_AndTheCrewsCutStaysOutOfTheBudget()
        {
            DepartmentBudget budget = new(Department.Cargo, 100);
            CargoLedger ledger = new();
            ledger.Sync(1, null, budget);
            ledger.PostExport(30, new ExportLine { Row = Row("vests", 100f, 0f), Amount = 2, Credits = 200, Cuts = 100 });
            Assert.AreEqual(200, budget.Balance);
            Assert.AreEqual(CargoLedgerKind.Export, ledger.Entries.Last().Kind);
            Assert.AreEqual(100, ledger.Entries.Last().Delta);

            StationBank bank = new(new System.Random(1));
            BankAccount account = bank.Open(new CrewRecordId(7), "Ada", Department.Engineering, PayGrade.Crew);
            int before = account.Balance;
            Assert.IsTrue(bank.Credit(new CrewRecordId(7), 100, "Export sale"));
            Assert.AreEqual(before + 100, account.Balance);
            Assert.IsFalse(bank.Credit(new CrewRecordId(8), 100, "Export sale"), "Nobody by that number: nothing is paid");
        }

        [Test]
        public void TheShippedPrices_AreSound_AndFitTheScreen()
        {
            ExportCatalog prices = DB.LoadAssetAtPath<ExportCatalog>(PricesPath);
            Assert.IsEmpty(prices.Validate());
            Assert.LessOrEqual(prices.Rows.Count, CargoConsoleSnapshot.MaxExports);
        }

        [Test]
        public void NoPack_SellsBackForMoreThanItCosts()
        {
            ExportCatalog prices = DB.LoadAssetAtPath<ExportCatalog>(PricesPath);
            SupplyCatalog packs = DB.LoadAssetAtPath<SupplyCatalog>(PacksPath);
            GameObject shelf = new("Shelf");
            shelf.SetActive(false); // nothing on it wakes up
            List<string> profits = new();
            try
            {
                foreach (SupplyPack pack in packs.Packs)
                {
                    ExportMarket market = new();
                    ExportReport report = new();
                    foreach (ObjectAssetReference content in pack.Contents)
                    {
                        Sell(content, shelf.transform, prices, market, report);
                    }

                    bool nailed = SupplyCrateStyles.NeedsCrowbar(pack.CrateStyle);
                    float crate = prices.Rows.First(row => row.Measure == (nailed ? ExportMeasure.WoodenCrate : ExportMeasure.Crate)).Price;
                    int back = report.Total + Mathf.CeilToInt(crate) + PackingSlipAudit.Reward(pack.Cost)
                        + PackingSlipAudit.SignatureBonus(pack.Cost);
                    TestContext.WriteLine($"{pack.Id}: costs {pack.Cost}, sells back for {back}");
                    if (back > pack.Cost)
                    {
                        profits.Add($"{pack.Id} costs {pack.Cost} and sells back for {back}");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(shelf);
            }

            Assert.IsEmpty(profits, string.Join("\n", profits));
        }

        /// <summary>Appraises a fresh one of <paramref name="content"/> and everything it comes filled with.</summary>
        private static void Sell(ObjectAssetReference content, Transform shelf, ExportCatalog prices, ExportMarket market, ExportReport report)
        {
            GameObject prefab = DB.LoadAssetAtPath<GameObject>(DB.GUIDToAssetPath(content.Id));
            Assert.IsNotNull(prefab, content.name);
            GameObject thing = Object.Instantiate(prefab, shelf);
            if (thing.TryGetComponent(out Item item) && item.InitialStackCount > 1)
            {
                // As the server fills it on spawn; nothing is networked here.
                const BindingFlags field = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; // FishNet makes a SyncVar public
                ((SyncVar<int>)typeof(Item).GetField("_stackCount", field).GetValue(item)).SetInitialValues(item.InitialStackCount);
                Assert.AreEqual(item.InitialStackCount, item.StackCount, content.name + ": a full stack");
            }

            foreach (ContainerStartingContents filling in thing.GetComponentsInChildren<ContainerStartingContents>(true))
            {
                foreach (ObjectAssetReference packed in filling.Items)
                {
                    Sell(packed, shelf, prices, market, report);
                }
            }

            ExportAppraiser.Appraise(thing, prices, market, report);
        }
    }
}
