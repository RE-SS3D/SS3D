using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Systems.Cargo;
using SS3D.Systems.IdAccess;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// What was asked for with this card, and what Cargo sells, by category, with a page for each thing. For a head of
    /// staff also what waits to be decided and the next shipment. On a computer it is a shop with the shuttle over it and, for whoever
    /// may order at once, the cart beside it.
    /// </summary>
    public sealed partial class SupplyRequestsView : ComputerAppView
    {
        // Pages among the categories, for a head of staff.
        private const string RequestsPage = "Requests";
        private const string ShipmentPage = "Next shipment";

        private const string PrivateOnly = "Private only";

        private SupplyRequestsReport _supply = new();
        private string _category;
        private string _pack;
        private bool _asked;

        /// <summary>The department pays rather than Cargo.</summary>
        private bool _forDepartment;
        private string _reason = string.Empty;

        /// <summary>Everything is bought from the card's own account (/tg/'s Buy Privately). Off each time the app opens and for each new card.</summary>
        private bool _isPrivate;
        private VisualElement _answer;

        /// <summary>What the card on the page being shown lets its holder do.</summary>
        private (bool HasCard, Department Department, bool HasAccount, bool OrdersAtOnce) _shownFor;

        public override string Id => SupplyRequestsApp.AppId;

        /// <summary>What to do to get a goody, which only an account can pay for.</summary>
        private string HowToBuy => _supply.Funds >= 0 ? "Only sold privately. Turn on Buy privately to get it"
            : _supply.HasCard ? "Only sold privately, and this card has no account" : "Only sold privately. " + AskForCard;

        private (bool HasCard, Department Department, bool HasAccount, bool OrdersAtOnce) Holder =>
            (_supply.HasCard, _supply.Department, _supply.Funds >= 0, Desk != null);

        /// <summary>A head of staff's own department pays unless they say otherwise.</summary>
        private bool PaysFirst => Desk is { IsConsole: false } && _supply.Department != Department.None;

        public override bool Back()
        {
            if (_category == null)
            {
                return false;
            }

            Turn(_pack != null ? _category : null, null);
            return true;
        }

        private string StateOf(CargoOrderState state, int seconds) => state switch
        {
            CargoOrderState.Pending => "Waiting",
            CargoOrderState.Approved => "In cart",
            CargoOrderState.Shipped => ComputerParts.Minutes(Left(seconds)),
            CargoOrderState.Denied => "Denied",
            CargoOrderState.Cancelled => "Cancelled",
            _ => "Delivered",
        };

        protected override void Read(BinaryReader data)
        {
            _supply = SupplyRequestsReport.Read(data);
            _heard ??= _supply.Answers;
        }

        protected override void Refresh()
        {
            if (_program?.panel != null && _supply.Packs.Count > 0)
            {
                Fill();
            }

            // What is being typed stays; only the answer is shown.
            else if (_pack != null && _answer?.panel != null && _shownFor == Holder)
            {
                ShowAnswer();
            }
            else
            {
                Redraw();
            }
        }

        protected override void Draw(ComputerPage page)
        {
            if (_supply.Packs.Count == 0)
            {
                page.Body.Add(ComputerParts.Prompt("Cargo isn't taking requests"));
                return;
            }

            if (OnComputer)
            {
                DrawProgram(page);
                return;
            }

            if (Desk == null && _category is (RequestsPage or ShipmentPage))
            {
                _category = null;
            }

            SupplyRequestsReport.Pack chosen = _supply.Packs.Find(pack => pack.Id == _pack);
            if (chosen != null)
            {
                DrawPack(page, chosen);
            }
            else if (_category == RequestsPage && Desk != null)
            {
                DrawRequests(page);
            }
            else if (_category == ShipmentPage && Desk != null)
            {
                DrawShipment(page);
            }
            else if (_category != null)
            {
                page.Title = _category;
                page.AddRow(PrivateSwitch());
                foreach (SupplyRequestsReport.Pack pack in _supply.Packs.Where(pack => pack.Category == _category))
                {
                    VisualElement row = ComputerParts.Row("crate", pack.Name, _isPrivate ? pack.PrivatePrice + " cr" : pack.IsGoody ? PrivateOnly : pack.Price + " cr", () => Turn(_category, pack.Id));
                    row.EnableInClassList("is-own", _isPrivate);
                    page.AddRow(row);
                }
            }
            else
            {
                DrawHome(page);
            }
        }

        private void DrawHome(ComputerPage page)
        {
            if (Desk != null)
            {
                page.AddRow(ComputerParts.Head($"{DepartmentDisplay.GetName(Desk.Department)} budget, {Desk.Balance} cr"));
                page.AddRow(ComputerParts.Row("crate", RequestsPage, Desk.Requests.Count.ToString(), () => Turn(RequestsPage, null)));
                page.AddRow(ComputerParts.Row("crate", ShipmentPage, Desk.CartCost + " cr", () => Turn(ShipmentPage, null)));
            }

            if (_supply.Orders.Count > 0)
            {
                page.AddRow(ComputerParts.Head("Your requests"));
            }

            foreach ((int id, string name, int price, CargoOrderState state, int seconds) in _supply.Orders)
            {
                VisualElement order = ComputerParts.Box("pda-fact");
                order.Add(ComputerParts.Two(name, ComputerParts.Text($"Order #{id}, {price} cr", "pda-row__sub")));
                order.Add(ComputerParts.Clock(() => StateOf(state, seconds), "pda-row__now"));
                page.AddRow(order);
            }

            page.AddRow(ComputerParts.Head(_isPrivate ? "Buy" : Desk != null ? "Order" : "Ask for"));
            page.AddRow(PrivateSwitch());
            foreach (IGrouping<string, SupplyRequestsReport.Pack> category in _supply.Packs.GroupBy(pack => pack.Category))
            {
                string name = category.Key;
                page.AddRow(ComputerParts.Row("crate", name, category.Count().ToString(), () => Turn(name, null)));
            }
        }

        /// <summary>What the crew asks for. Whatever is approved here, the head of staff's own department pays.</summary>
        private void DrawRequests(ComputerPage page)
        {
            page.Title = RequestsPage;
            if (Desk.Requests.Count == 0)
            {
                page.Body.Add(ComputerParts.Prompt("Nobody is waiting"));
                return;
            }

            foreach (SupplyDeskReport.Line request in Desk.Requests)
            {
                string why = request.Reason.Length > 0 ? $"{request.By}: {request.Reason}" : request.By;
                AddLine(page, request, why);
                VisualElement ends = ComputerParts.Box("pda-ends", "pda-ends--row");
                ends.Add(ComputerParts.Push("Deny", () => Send(SupplyRequestsApp.Deny, request.Id)));
                ComputerTap approve = ComputerParts.Push("Approve", () => Send(SupplyRequestsApp.Approve, request.Id));
                approve.AddToClassList("pda-push--last");
                ends.Add(approve);
                page.AddRow(ends);
            }
        }

        private void DrawShipment(ComputerPage page)
        {
            page.Title = ShipmentPage;
            if (Desk.Cart.Count == 0)
            {
                page.Body.Add(ComputerParts.Prompt("Nothing is in the next shipment"));
                return;
            }

            foreach (SupplyDeskReport.Line line in Desk.Cart)
            {
                AddLine(page, line, line.PaidBy.Length > 0 ? $"{line.By}, {line.PaidBy}" : line.By);
                if (!line.IsDepartments)
                {
                    VisualElement ends = ComputerParts.Box("pda-ends", "pda-ends--row");
                    ComputerTap remove = ComputerParts.AskingPush("Take out", "Sure?", () => Send(SupplyRequestsApp.SetAmount, line.Id, "0"));
                    remove.AddToClassList("pda-push--last");
                    ends.Add(remove);
                    page.AddRow(ends);
                }
            }
        }

        private static void AddLine(ComputerPage page, SupplyDeskReport.Line line, string under)
        {
            VisualElement fact = ComputerParts.Box("pda-fact");
            fact.Add(ComputerParts.Two(line.Amount > 1 ? $"{line.Name} ×{line.Amount}" : line.Name, ComputerParts.Text(under, "pda-row__sub")));
            fact.Add(ComputerParts.Text(line.IsDepartments ? "Free" : line.Price * line.Amount + " cr", "pda-row__now"));
            page.AddRow(fact);
        }

        private void DrawPack(ComputerPage page, SupplyRequestsReport.Pack pack)
        {
            _shownFor = Holder;
            page.Title = pack.Name;
            page.Body.AddToClassList("pda-page--padded");
            VisualElement words = ComputerParts.Box("pda-about__words");
            words.Add(ComputerParts.Text(pack.Description, "pda-about__text"));
            Label price = ComputerParts.Text(_isPrivate ? $"{pack.PrivatePrice} cr from your account, paid when it ships" : $"{pack.Price} cr, paid when it ships",
                "pda-about__size");
            price.EnableInClassList("is-own", _isPrivate);
            if (_isPrivate || !pack.IsGoody)
            {
                words.Add(price);
            }

            VisualElement top = ComputerParts.Box("pda-about__top");
            top.Add(ComputerParts.Icon("crate", "pda-about__icon"));
            top.Add(words);
            page.Body.Add(top);

            page.Body.Add(PrivateSwitch());
            if (!pack.IsGoody && !_isPrivate)
            {
                DrawTerms(page);
            }

            _answer = ComputerParts.Box("pda-about__state");
            page.Body.Add(_answer);
            ShowAnswer();
            VisualElement end = ComputerParts.Box("pda-ends");
            ComputerTap order = _isPrivate
                ? ComputerParts.Push($"Buy, {pack.PrivatePrice} cr", () => Ask(SupplyRequestsApp.Buy, pack.Id))
                : ComputerParts.Push(pack.IsGoody ? PrivateOnly : Desk != null ? "Order" : "Request", () => Ask(
                    _forDepartment ? SupplyRequestsApp.RequestForDepartment : SupplyRequestsApp.Request, SupplyRequestsApp.Words(pack.Id, _reason)));
            order.SetEnabled(_isPrivate || !pack.IsGoody);
            order.EnableInClassList("is-own", _isPrivate);
            order.AddToClassList("pda-push--last");
            end.Add(order);
            page.Body.Add(end);
        }

        /// <summary>Who pays for all that is ordered from here on: the card's own account, or not. Needs an account to turn on.</summary>
        private VisualElement PrivateSwitch()
        {
            _isPrivate &= _supply.Funds >= 0;
            Label money = OnComputer ? null : ComputerParts.Text(_supply.Funds >= 0 ? $"You have {_supply.Funds} cr" : _supply.HasCard ? "No account" : "No ID card", "pda-row__now");
            VisualElement row = ComputerParts.Choice("Buy privately", _isPrivate, false, () =>
            {
                _isPrivate = !_isPrivate;
                if (OnComputer)
                {
                    Fill();
                }
                else
                {
                    Redraw();
                }
            }, money);
            row.AddToClassList("pda-own");
            row.SetEnabled(_supply.Funds >= 0);
            return row;
        }

        /// <summary>Why it is asked for, and who is to pay when that needn't be Cargo.</summary>
        private void DrawTerms(ComputerPage page)
        {
            if (Desk == null)
            {
                TextField reason = ComputerParts.Field(_reason, CargoLedger.MaxWords, false, text => _reason = text);
                reason.textEdition.placeholder = "Why you need it";
                VisualElement asked = ComputerParts.Box("pda-asked");
                asked.Add(ComputerParts.Text("Reason", "pda-fact__name"));
                asked.Add(reason);
                page.Body.Add(asked);
            }

            if (_supply.Department != Department.None)
            {
                page.Body.Add(ComputerParts.Choice("Cargo pays", !_forDepartment, true, () => PayFrom(false)));
                page.Body.Add(ComputerParts.Choice(DepartmentDisplay.GetName(_supply.Department) + " pays", _forDepartment, true, () => PayFrom(true)));
            }
        }

        private void PayFrom(bool department)
        {
            _forDepartment = department;
            Redraw();
        }

        private void Ask(byte action, string text)
        {
            _asked = true;
            Send(action, 0, text);
        }

        private void ShowAnswer()
        {
            _answer.Clear();
            bool isForSale = _isPrivate || _supply.Packs.Exists(pack => pack.Id == _pack && !pack.IsGoody);
            string no = !isForSale ? HowToBuy : _asked && _supply.IsRefusal ? _supply.Answer : string.Empty;
            if (no.Length > 0)
            {
                _answer.Add(ComputerParts.Text(no, "pda-about__note", "is-danger"));
            }
            else if (_asked && _supply.Orders.Count > 0)
            {
                (int id, string _, int _, CargoOrderState state, int seconds) = _supply.Orders[0];
                _answer.Add(ComputerParts.Clock(() => state switch
                {
                    CargoOrderState.Pending => $"Order #{id} waits for approval",
                    CargoOrderState.Approved => $"Order #{id} is in Cargo's cart",
                    CargoOrderState.Shipped => $"Order #{id} comes in {ComputerParts.Minutes(Left(seconds))}",
                    _ => $"Order #{id}: {StateOf(state, seconds)}",
                }, "pda-about__note"));
            }
            else if (_asked)
            {
                _answer.Add(ComputerParts.Text(_supply.Answer, "pda-about__note"));
            }
        }

        private void Turn(string category, string pack)
        {
            _category = category;
            _pack = pack;
            _asked = false;
            _forDepartment = PaysFirst;
            _reason = string.Empty;
            TurnPage();
        }
    }
}
