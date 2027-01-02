using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Market;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// The galactic materials market (/tg/ <c>MatMarket.tsx</c>), laid out like the other shops (<see cref="ShopParts"/>): a line for
    /// each material with its price, which way that goes, and how many sheets to add. Beside them the order, and the market's news.
    /// </summary>
    public sealed class MaterialsMarketView : ComputerAppView
    {
        private static readonly int[] Amounts = { 1, 5, 10, 25, 50 };

        private MaterialsMarketReport _market = new();
        private ComputerPane _top;
        private ComputerPane _list;
        private ComputerPane _side;
        private ComputerPane _news;

        public override string Id => MaterialsMarketApp.AppId;

        private string Payer => _market.ForCargo ? "Cargo budget" : "Your account";

        protected override void Read(BinaryReader data) => _market = MaterialsMarketReport.Read(data);

        protected override void Refresh()
        {
            if (_list?.panel != null && _market.Goods.Count > 0)
            {
                Fill();
            }
            else
            {
                Redraw();
            }
        }

        protected override void Draw(ComputerPage page)
        {
            if (_market.Goods.Count == 0)
            {
                page.Body.Add(ComputerParts.Prompt("The market is closed until the shift starts"));
                return;
            }

            VisualElement program = ComputerProgramParts.Program(page);
            program.AddToClassList("pda-shop");
            _top = new ComputerPane("pda-shop__top");
            program.Add(_top);
            VisualElement columns = ComputerParts.Box("pda-shop__columns");
            _list = new ComputerPane("pda-shop__list");
            VisualElement right = ComputerParts.Box("pda-side");
            _side = new ComputerPane("pda-trade__order");
            _news = new ComputerPane("pda-trade__news");
            right.Add(_side);
            right.Add(_news);
            columns.Add(_list);
            columns.Add(right);
            program.Add(columns);
            Fill();
        }

        private static string Name(MaterialsMarketReport.Good good) => char.ToUpperInvariant(good.Name[0]) + good.Name[1..];

        private static string Count(int amount) => amount.ToString("#,0", CultureInfo.InvariantCulture);

        private void Fill()
        {
            _top.Show((_market.Card, _market.Refusal), FillTop);
            string goods = string.Join("\n", _market.Goods);
            _list.Show((goods, _market.Funds, _market.OrderPrice, _market.ForCargo, _market.Card), FillGoods);
            _side.Show((goods, _market.Funds, _market.OrderPrice, _market.ForCargo, _market.MayUseBudget, _market.Card), FillOrder);
            _news.Show(string.Join("\n", _market.News), FillNews);
        }

        private void FillTop(ComputerPane pane)
        {
            VisualElement words = ComputerParts.Box("pda-orders__words");
            words.Add(ComputerParts.Text("Galactic materials market", "pda-side__name"));
            string no = _market.Card.Length == 0 ? AskForCard + " to buy" : _market.Refusal;
            words.Add(no.Length > 0
                ? ComputerParts.Text(no, "pda-side__words", "is-danger")
                : ComputerParts.Text("Click an amount to add sheets to the order. To sell, use a stack on this computer.", "pda-side__dim"));
            pane.Add(words);
            pane.Add(ComputerParts.Clock(() => "Prices change in " + ComputerParts.Minutes(Left(_market.SecondsToUpdate)), "pda-orders__ready"));
        }

        private void FillGoods(ComputerPane pane)
        {
            PullList lines = new();
            pane.Add(lines);
            foreach (MaterialsMarketReport.Good good in _market.Goods)
            {
                lines.Add(GoodLine(good));
            }
        }

        private VisualElement GoodLine(MaterialsMarketReport.Good good)
        {
            VisualElement line = ComputerParts.Box("pda-trade");
            VisualElement words = ComputerParts.Box("pda-trade__words");
            words.Add(ComputerParts.Text(Name(good), "pda-side__name"));
            string stock = good.Stock > 0 ? $"{Count(good.Stock)} in stock" : "Sold out";
            words.Add(ComputerParts.Text($"{stock}. Sells for {good.SellsFor}%", "pda-side__dim"));
            if (good.Ordered > 0)
            {
                words.Add(ComputerParts.Text($"{Count(good.Ordered)} in {(_market.ForCargo ? "Cargo's" : "your")} order", "pda-trade__ordered"));
            }

            line.Add(words);

            (string icon, string tone) = good.Trend switch
            {
                MarketTrend.Up => ("trend-up", "is-up"),
                MarketTrend.Down => ("trend-down", "is-down"),
                _ => ("minus", "is-flat"),
            };
            line.Add(ComputerParts.Icon(icon, "pda-trade__trend", tone));
            VisualElement price = ComputerParts.Box("pda-trade__price");
            price.Add(ComputerParts.Text(ShopParts.Credits(good.Price), "pda-trade__now"));
            price.Add(ComputerParts.Text($"{Count(good.Lowest)} to {Count(good.Highest)}", "pda-side__dim"));
            line.Add(price);

            foreach (int amount in Amounts)
            {
                ComputerTap buy = ComputerParts.Push("+" + amount, () => Send(MaterialsMarketApp.Buy, amount, good.Id));
                buy.AddToClassList("pda-trade__buy");
                buy.SetEnabled(MayAdd(good, amount));
                line.Add(buy);
            }

            return line;
        }

        /// <summary>Whether the server would take it, as far as the screen knows.</summary>
        private bool MayAdd(MaterialsMarketReport.Good good, int amount)
        {
            int all = good.Ordered + amount;
            int cost = good.Price * amount;
            int after = _market.OrderPrice == 0 ? CargoSheetOrders.PriceOf(cost, !_market.ForCargo)
                : _market.OrderPrice + CargoSheetOrders.PriceOf(cost, !_market.ForCargo) - CargoSheetOrders.CrateFee;
            return _market.Card.Length > 0 && all <= good.Stock && all <= CargoSheetOrders.Max && after <= _market.Funds;
        }

        private void FillOrder(ComputerPane pane)
        {
            List<MaterialsMarketReport.Good> ordered = _market.Goods.Where(good => good.Ordered > 0).ToList();
            pane.Add(ShopParts.ColumnHead(_market.ForCargo ? "Cargo's order" : "Your order",
                ordered.Count > 0 ? ComputerParts.AskingPush("Clear", "Sure?", () => Send(MaterialsMarketApp.Clear)) : null));
            PullList lines = new();
            pane.Add(lines);
            foreach (MaterialsMarketReport.Good good in ordered)
            {
                VisualElement line = ComputerParts.Box("pda-side__line");
                VisualElement row = ComputerParts.Box("pda-side__row");
                row.Add(ComputerParts.Text(Name(good), "pda-side__name"));
                row.Add(ComputerParts.Text("×" + Count(good.Ordered), "pda-side__value"));
                line.Add(row);
                lines.Add(line);
            }

            if (ordered.Count == 0)
            {
                lines.Add(ShopParts.Empty($"Nothing ordered. The crate adds {ShopParts.Credits(CargoSheetOrders.CrateFee)}"
                    + $"{(_market.ForCargo ? string.Empty : ", and buying privately a tenth")}."));
            }

            if (_market.MayUseBudget)
            {
                pane.Add(ComputerParts.Choice("Cargo's budget pays", _market.ForCargo, false,
                    () => Send(MaterialsMarketApp.PayWith, _market.ForCargo ? 0 : 1)));
            }

            VisualElement sums = ComputerParts.Box("pda-side__end");
            sums.Add(ShopParts.Sum(Payer, _market.Funds >= 0 ? ShopParts.Credits(_market.Funds) : "None", _market.Funds < 0));
            if (_market.OrderPrice > 0)
            {
                sums.Add(ShopParts.Sum("Sheets", ShopParts.Credits(_market.OrderPrice - CargoSheetOrders.CrateFee)));
                sums.Add(ShopParts.Sum("Crate", ShopParts.Credits(CargoSheetOrders.CrateFee)));
                sums.Add(ShopParts.Sum("To pay", ShopParts.Credits(_market.OrderPrice)));
                sums.Add(ComputerParts.Text("Nothing is paid yet. The order is in the supply console's cart, and is paid when the cargo shuttle leaves CentCom with it.",
                    "pda-side__words", "pda-trade__terms"));
            }

            pane.Add(sums);
        }

        private void FillNews(ComputerPane pane)
        {
            pane.Add(ShopParts.ColumnHead("Market news"));
            PullList lines = new();
            pane.Add(lines);
            foreach ((int seconds, string text) in _market.News)
            {
                VisualElement line = ComputerParts.Box("pda-side__line");
                line.Add(ComputerParts.Text(ComputerParts.Minutes(seconds), "pda-side__dim"));
                line.Add(ComputerParts.Text(text, "pda-side__words"));
                lines.Add(line);
            }

            if (_market.News.Count == 0)
            {
                lines.Add(ShopParts.Empty("No news yet."));
            }
        }
    }
}
