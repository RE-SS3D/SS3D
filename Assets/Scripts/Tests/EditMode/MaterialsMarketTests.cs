using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Market;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using UnityEngine;
using AssetDatabase = UnityEditor.AssetDatabase;

namespace SS3D.Tests.EditMode
{
    // Guards: the materials market (cargo.md §7b): prices stay in their range and only move each minute, buying makes the rest dearer and selling cheaper, a buyer has one open order that the supply console can't touch, and what has sold out by the time it ships is neither sent nor paid for · Not cheaper because: already the cheapest tier (plain C#, no scene)
    public class MaterialsMarketTests
    {
        private readonly List<Object> _made = new();
        private ExportRow _silver;
        private ExportRow _gold;
        private MaterialsMarket _market;
        private CargoLedger _ledger;
        private DepartmentBudget _budget;
        private StationBank _bank;

        [SetUp]
        public void SetUp()
        {
            _silver = Sheets("silver", 50, 1000);
            _gold = Sheets("gold", 125, 200);
            _market = new MaterialsMarket(new System.Random(5));
            _market.Open(new ExportRow[] { _silver, _gold, ExportRow.Create("vest", "vests", ExportMeasure.Each, 100f, null) }, 0);
            SupplyCatalog catalog = SupplyCatalog.Create(new[] { "Medical" }, System.Array.Empty<SupplyPack>());
            _made.Add(catalog);
            _budget = new DepartmentBudget(Department.Cargo, 5000);
            _bank = new StationBank(new System.Random(1));
            _ledger = new CargoLedger();
            _ledger.Sync(1, catalog, _budget, _bank);
        }

        [TearDown]
        public void TearDown()
        {
            _made.ForEach(Object.DestroyImmediate);
            _made.Clear();
        }

        [Test]
        public void OnlySheetsAreTraded_AtTheirOwnPriceToBeginWith()
        {
            CollectionAssert.AreEqual(new[] { "silver", "gold" }, _market.Goods.Select(good => good.Row.Id));
            MarketGood silver = _market.Find("silver");
            Assert.AreEqual(50, silver.Price);
            Assert.That(silver.Stock, Is.InRange(500, 1500));
            _market.Tick(59);
            Assert.AreEqual(50, silver.Price, "Nothing moves before the first minute");
            Assert.AreEqual(1, _market.SecondsToUpdate(59));
        }

        [Test]
        public void HoursOfTrade_StayInTheirRange_AndMakeNews()
        {
            HashSet<int> prices = new();
            for (int seconds = 60; seconds <= 60 * 600; seconds += 60)
            {
                _market.Tick(seconds);
                foreach (MarketGood good in _market.Goods)
                {
                    Assert.That(good.Price, Is.InRange(good.Row.Lowest, good.Row.Highest));
                    Assert.That(good.Stock, Is.InRange(0, good.Row.Stock * 2));
                }

                prices.Add(_market.Find("gold").Price);
            }

            Assert.Greater(prices.Count, 20, "Prices move");
            Assert.IsNotEmpty(_market.News);
            StringAssert.EndsWith(".", _market.News[0].Text);
        }

        [Test]
        public void Buying_MakesTheRestDearer_AndSelling_Cheaper()
        {
            MarketGood gold = _market.Find("gold");
            int stock = gold.Stock;
            _market.Bought(gold, stock / 4);
            Assert.Greater(gold.Price, 125);
            int dear = gold.Price;
            _market.Sold(_gold, 50);
            Assert.Less(gold.Price, dear);
            Assert.AreEqual(stock - (stock / 4) + 50, gold.Stock);
        }

        [Test]
        public void AQuote_SellsAtTheMarketsPrice_AndLeavesItAlone()
        {
            ExportMarket exports = new();
            exports.Sync(1, 0, new ExportRow[] { _silver });
            MarketGood silver = exports.Materials.Find("silver");
            exports.Materials.Bought(silver, silver.Stock / 2);
            Assert.AreEqual(silver.Price, exports.PriceOf(_silver, 50f));
            int price = silver.Price;
            exports.Copy().Sold(_silver, 100);
            Assert.AreEqual(price, silver.Price);
            exports.Sync(2, 0, new ExportRow[] { _silver });
            Assert.AreEqual(50f, exports.PriceOf(_silver, 50f), "A new round, a fresh market");
        }

        [Test]
        public void SheetsAddUpInOneOrder_ThatOnlyTheMarketClears()
        {
            MarketGood silver = _market.Find("silver");
            Assert.AreEqual(CargoRefusal.NoCard, _ledger.Sheets.TryOrder(silver, 5, null, default, true, 0, out _));
            Assert.AreEqual(CargoRefusal.None, _ledger.Sheets.TryOrder(silver, 5, "Ada", new CrewRecordId(7), true, 0, out CargoOrder order));
            Assert.AreEqual(450, order.Price, "Five sheets and the crate");
            Assert.AreEqual(CargoRefusal.None, _ledger.Sheets.TryOrder(_market.Find("gold"), 10, "Bo", new CrewRecordId(8), true, 0, out CargoOrder same));
            Assert.AreSame(order, same, "Cargo has one");
            Assert.AreEqual(1700, order.Price);
            Assert.AreEqual(CargoRefusal.NotInStock, _ledger.Sheets.TryOrder(silver, silver.Stock, "Ada", new CrewRecordId(7), true, 0, out _));
            Assert.AreEqual(CargoRefusal.NoFunds, _ledger.Sheets.TryOrder(silver, 100, "Ada", new CrewRecordId(7), true, 0, out _));

            List<CargoOrder> removed = new();
            Assert.AreEqual(CargoRefusal.MarketsOwn, _ledger.TryRemove(order.Id, 1, "Ada", 0, removed));
            Assert.AreEqual(CargoRefusal.EmptyCart, _ledger.TryClearCart("Ada", 0, removed));
            Assert.AreEqual(CargoRefusal.None, _ledger.Sheets.TryClear("Ada", new CrewRecordId(7), true, 0));
            Assert.AreEqual(CargoOrderState.Cancelled, order.State);
            Assert.AreEqual(5000, _ledger.Balance);
        }

        [Test]
        public void APrivateOrder_CostsATenthMore_AndIsTheBuyersOwn()
        {
            CrewRecordId ada = new(7);
            BankAccount account = _bank.Open(ada, "Ada", Department.Engineering, PayGrade.Crew);
            _bank.Credit(ada, 1000, "Test");
            int before = account.Balance;
            _ledger.Sheets.TryOrder(_market.Find("silver"), 10, "Ada", ada, false, 0, out CargoOrder order);
            Assert.AreEqual(750, order.Price);
            Assert.IsNull(_ledger.Sheets.Find(ada, true));
            _ledger.Ship(60, 60, 5, _market);
            Assert.AreEqual(CargoOrderState.Shipped, order.State);
            Assert.AreEqual(before - 750, account.Balance);
        }

        [Test]
        public void WhatSoldOutSince_IsLeftOut_AndNotPaidFor()
        {
            MarketGood silver = _market.Find("silver");
            MarketGood gold = _market.Find("gold");
            _ledger.Sheets.TryOrder(silver, 10, "Ada", new CrewRecordId(7), true, 0, out CargoOrder order);
            _ledger.Sheets.TryOrder(gold, 10, "Ada", new CrewRecordId(7), true, 0, out _);
            _market.Bought(gold, gold.Stock);
            _market.Bought(silver, silver.Stock - 4);
            CargoDispatch dispatch = _ledger.Ship(60, 60, 5, _market);
            Assert.AreEqual(1, dispatch.Adjusted.Count);
            Assert.AreEqual(4, SupplyPack.OfSheets(order).Contents.Count);
            Assert.AreEqual(400, order.Price);
            Assert.AreEqual(4600, _ledger.Balance);
            Assert.AreEqual(0, silver.Stock);

            _ledger.Sheets.TryOrder(gold, 1, "Ada", new CrewRecordId(7), true, 0, out CargoOrder none);
            Assert.IsNull(none, "Sold out");
        }

        [Test]
        public void TheScreensReport_ArrivesWhole()
        {
            MaterialsMarketReport sent = new()
            {
                Card = "Ana Lima", MayUseBudget = true, ForCargo = true, Funds = 900, OrderPrice = 450, OrderId = 3, Refusal = "No", SecondsToUpdate = 41,
            };
            sent.Goods.Add(new MaterialsMarketReport.Good("gold", "gold sheets", 130, 62, 375, 190, MarketTrend.Up, 96, 5));
            sent.News.Add((61, "Lockdown!"));
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream);
            sent.Write(writer);
            stream.Position = 0;
            using BinaryReader reader = new(stream);
            MaterialsMarketReport got = MaterialsMarketReport.Read(reader);
            Assert.AreEqual(stream.Length, stream.Position);
            Assert.AreEqual((sent.Card, sent.MayUseBudget, sent.ForCargo, sent.Funds, sent.OrderPrice, sent.OrderId, sent.Refusal, sent.SecondsToUpdate),
                (got.Card, got.MayUseBudget, got.ForCargo, got.Funds, got.OrderPrice, got.OrderId, got.Refusal, got.SecondsToUpdate));
            CollectionAssert.AreEqual(sent.Goods, got.Goods);
            CollectionAssert.AreEqual(sent.News, got.News);
        }

        [Test]
        public void TheGameTrades_TgsEightMaterials_AndTheirSheetsExist()
        {
            ExportCatalog prices = AssetDatabase.LoadAssetAtPath<ExportCatalog>("Assets/Content/Data/Cargo/ExportCatalog.asset");
            ExportRow[] traded = prices.Rows.Where(row => row.IsTraded).ToArray();
            CollectionAssert.AreEquivalent(new[] { "steel", "glass", "silver", "gold", "titanium", "uranium", "bluespace", "diamond" }, traded.Select(row => row.Id));
            Assert.IsTrue(traded.All(row => !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(row.Sheet.Id))));
        }

        private ExportRow Sheets(string material, int price, int stock)
        {
            ObjectAssetReference sheet = ScriptableObject.CreateInstance<ObjectAssetReference>();
            sheet.name = sheet.Id = material;
            _made.Add(sheet);
            return ExportRow.Create(material, material + " sheets", ExportMeasure.Piece, price, new[] { sheet }, 0f).Traded(sheet, stock, price / 2);
        }
    }
}
