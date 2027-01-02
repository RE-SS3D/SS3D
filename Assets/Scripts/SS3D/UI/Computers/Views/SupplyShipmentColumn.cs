using System;
using System.Globalization;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.IdAccess;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// The column beside the shop that shows the next shipment (<see cref="SupplyRequestsView"/>): its lines, which step up and down
    /// at once before the server has answered, what is aboard, and what it all comes to.
    /// </summary>
    public sealed class SupplyShipmentColumn
    {
        private const long FlashMs = 60;
        private const float FlashSeconds = 0.3f;

        private readonly Action _changed;
        private readonly Action<byte, int, string> _send;

        private SupplyRequestsReport _supply;

        /// <summary>What was just put in the shipment, and until when its line is lit up.</summary>
        private (string Name, float Until) _lit;

        /// <param name="changed">Draws the page again after a line changed here.</param>
        /// <param name="send">Sends an action of <see cref="SupplyRequestsApp"/> to the server.</param>
        public SupplyShipmentColumn(Action changed, Action<byte, int, string> send)
        {
            _changed = changed;
            _send = send;
        }

        private SupplyDeskReport Desk => _supply.Desk;

        private bool AtConsole => Desk is { IsConsole: true };

        public void LightUp(string name) => _lit = (name, Time.realtimeSinceStartup + FlashSeconds);

        /// <summary>The next shipment, what is aboard or what CentCom said of it, and what it all comes to.</summary>
        public void Fill(ComputerPane pane, SupplyRequestsReport supply)
        {
            _supply = supply;
            ComputerTap clear = null;
            if (Desk.Cart.Exists(line => !line.IsFixed))
            {
                clear = ComputerParts.AskingPush("Clear", "Sure?", () => _send(SupplyRequestsApp.ClearCart, 0, string.Empty));
            }

            pane.Add(ShopParts.ColumnHead("Next shipment", clear));
            PullList lines = new();
            pane.Add(lines);
            foreach (SupplyDeskReport.Line line in Desk.Cart)
            {
                lines.Add(ShipmentLine(line));
            }

            if (Desk.Cart.Count == 0)
            {
                lines.Add(ShopParts.Empty($"Add packs from the shop. They come when {(AtConsole ? "you call" : "Cargo calls")} the shuttle."));
            }

            FillNews(pane);
            int cost = Desk.CartCost;
            VisualElement sums = ComputerParts.Box("pda-side__end");
            sums.Add(ShopParts.Sum(AtConsole ? "Budget" : DepartmentDisplay.GetName(Desk.Department) + " budget", ShopParts.Credits(Desk.Balance)));
            sums.Add(ShopParts.Sum("Shipment", ShopParts.Credits(cost)));
            sums.Add(ShopParts.Sum("Left after", ShopParts.Credits(Desk.Balance - cost), Desk.Balance < cost));
            pane.Add(sums);
        }

        private VisualElement ShipmentLine(SupplyDeskReport.Line line)
        {
            VisualElement box = ComputerParts.Box("pda-side__line");
            box.Add(ComputerParts.Text(line.Name, "pda-side__name"));
            string who = line.PaidBy.Length > 0 ? $"{line.By}, {line.PaidBy}" : line.By == _supply.Card ? string.Empty : line.By;
            if (who.Length > 0)
            {
                box.Add(ComputerParts.Text(who, "pda-side__dim"));
            }

            VisualElement row = ComputerParts.Box("pda-side__row");
            box.Add(row);
            row.Add(ComputerParts.Text(line.IsDepartments ? "Free" : ShopParts.Credits(line.Price * line.Amount), "pda-side__dim"));
            VisualElement steps = ComputerParts.Box("pda-side__steps");
            row.Add(steps);
            if (!line.IsFixed)
            {
                ComputerTap less = IconPush("minus", () => Step(line.Id, -1));
                less.SetEnabled(line.Id != 0);
                steps.Add(less);
            }

            steps.Add(ComputerParts.Text(line.Amount.ToString(CultureInfo.InvariantCulture), "pda-side__amount"));
            if (line.TakesMore)
            {
                ComputerTap more = IconPush("plus", () => Step(line.Id, 1));
                more.SetEnabled(line.Id != 0);
                steps.Add(more);
            }

            if (line.Name == _lit.Name && Time.realtimeSinceStartup < _lit.Until)
            {
                box.AddToClassList("is-new");
                box.schedule.Execute(() => box.RemoveFromClassList("is-new")).StartingIn(FlashMs);
            }

            return box;
        }

        private void FillNews(ComputerPane pane)
        {
            bool isBack = _supply.ShuttlePlace is CargoShuttlePlace.CentCom or CargoShuttlePlace.LeavingCentCom;
            if (isBack ? _supply.CentComMessage.Length == 0 : Desk.Aboard.Count == 0)
            {
                return;
            }

            VisualElement news = ComputerParts.Box("pda-side__news");
            news.Add(ComputerParts.Text(isBack ? "From CentCom" : _supply.ShuttlePlace == CargoShuttlePlace.ToStation ? "On board" : "Arrived, unload it",
                "pda-side__name"));
            PullList lines = new();
            news.Add(lines);
            pane.Add(news);
            if (isBack)
            {
                lines.Add(ComputerParts.Text(_supply.CentComMessage, "pda-side__words"));
                return;
            }

            foreach (SupplyDeskReport.Line line in Desk.Aboard)
            {
                lines.Add(ShopParts.Sum(line.Name, "×" + line.Amount));
            }
        }

        // A line on the screen may be of an earlier report than the one held now, so what is pressed on it goes by its number.
        private void Step(int order, int by)
        {
            SupplyDeskReport.Line line = Desk.Cart.Find(line => line.Id == order);
            if (line == null)
            {
                return;
            }

            int amount = line.Amount + by;

            // More of what somebody else ordered is a line of one's own, which the server makes.
            if (by < 0 || line.By == _supply.Card)
            {
                line.Amount = amount;
                if (amount == 0)
                {
                    Desk.Cart.Remove(line);
                }

                _changed();
            }

            _send(SupplyRequestsApp.SetAmount, order, amount.ToString(CultureInfo.InvariantCulture));
        }

        private static ComputerTap IconPush(string icon, System.Action tapped)
        {
            ComputerTap push = new(tapped, "pda-push", "pda-side__step");
            push.Add(ComputerParts.Icon(icon, "pda-side__sign"));
            return push;
        }
    }
}
