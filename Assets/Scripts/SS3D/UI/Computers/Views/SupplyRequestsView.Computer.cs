using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Rounds;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// On a computer: the shuttle, the shop with a search, and beside it what was ordered. At an ordering console, and for
    /// a head of staff or a cargo technician, the next shipment is there instead and a tab has the requests; the console also has the ledger and the
    /// shuttle's button. Under the categories a switch turns the whole shop to the buyer's own account, as /tg/'s does. Its page is drawn once
    /// and then changed in place. What Cargo adds or takes out shows at once, before the server has answered.
    /// </summary>
    public sealed partial class SupplyRequestsView
    {
        private const long SaidMs = 5000;
        private const long FlashMs = 60;
        private const float FlashSeconds = 0.3f;

        /// <summary>What a pack costs, where it says so, to show what the budget doesn't cover.</summary>
        private readonly List<(Label Label, int Cost)> _costs = new();

        private Tab _tab;
        private string _shelf;
        private string _search = string.Empty;

        /// <summary>How many of the server's answers were shown, so each is told once; null before the first data.</summary>
        private int? _heard;

        /// <summary>What was just put in the shipment, and until when its line is lit up.</summary>
        private (string Name, float Until) _lit;

        private VisualElement _program;
        private TextField _find;
        private ComputerPane _button;
        private ComputerPane _loan;
        private ComputerPane _tabs;
        private VisualElement _left;
        private ComputerPane _shelves;
        private ComputerPane _own;
        private ComputerPane _list;
        private ComputerPane _side;
        private Label _said;
        private IVisualElementScheduledItem _hush;

        private enum Tab
        {
            Shop,
            Requests,
            Ledger,
        }

        private SupplyDeskReport Desk => _supply.Desk;

        private bool AtConsole => Desk is { IsConsole: true };

        private static string KeyOf(IEnumerable<SupplyDeskReport.Line> lines) => string.Join("\n", lines.Select(line =>
            $"{line.Id}\t{line.Amount}\t{line.Name}\t{line.Price}\t{line.By}\t{line.PaidBy}\t{line.Reason}"));

        private static ComputerTap IconPush(string icon, System.Action tapped)
        {
            ComputerTap push = new(tapped, "pda-push", "pda-side__step");
            push.Add(ComputerParts.Icon(icon, "pda-side__sign"));
            return push;
        }

        private void DrawProgram(ComputerPage page)
        {
            _program = ComputerProgramParts.Program(page);
            _program.AddToClassList("pda-shop");

            VisualElement top = ComputerParts.Box("pda-shop__top");
            top.Add(new ShuttleTrack(() => (_supply.ShuttlePlace, Left(_supply.ShuttleSeconds), _supply.ShuttleTripSeconds)));
            _button = new ComputerPane("pda-shop__send");
            top.Add(_button);
            _loan = new ComputerPane("pda-shop__loan");

            VisualElement bar = ComputerParts.Box("pda-shop__bar");
            _tabs = new ComputerPane("pda-shop__tabs");
            _find = ComputerParts.Field(_search, 40, false, Search);
            _find.textEdition.placeholder = "Search packs and contents";
            _find.AddToClassList("pda-shop__find");
            bar.Add(_tabs);
            bar.Add(_find);

            VisualElement columns = ComputerParts.Box("pda-shop__columns");
            _shelves = new ComputerPane("pda-shop__shelves");
            _list = new ComputerPane("pda-shop__list");
            _side = new ComputerPane("pda-side");
            _own = new ComputerPane("pda-shop__own");
            _left = ComputerParts.Box("pda-shop__left");
            _left.Add(_shelves);
            _left.Add(_own);
            columns.Add(_left);
            columns.Add(_list);
            columns.Add(_side);

            _said = ComputerParts.Text(string.Empty, "pda-shop__said");
            _program.Add(top);
            _program.Add(_loan);
            _program.Add(bar);
            _program.Add(columns);
            _program.Add(_said);
            Fill();
        }

        /// <summary>Shows what there is now wherever it isn't shown yet.</summary>
        private void Fill()
        {
            if (Desk == null || (_tab == Tab.Ledger && !AtConsole))
            {
                _tab = Tab.Shop;
            }

            // A card that may see fewer packs can take the open shelf away.
            if (!_supply.Packs.Exists(pack => pack.Category == _shelf))
            {
                _shelf = _supply.Packs[0].Category;
            }

            _isPrivate &= _supply.Funds >= 0;
            _button.Show((AtConsole, _supply.ShuttlePlace), FillButton);
            _loan.Show(ShuttleLoanStrip.KeyOf(Desk, _supply.ShuttlePlace),
                pane => ShuttleLoanStrip.Fill(pane, Desk, _supply.ShuttlePlace, () => Send(SupplyRequestsApp.LendShuttle)));
            _tabs.Show((Desk != null, AtConsole, _tab, Desk?.Requests.Count), FillTabs);
            _find.EnableInClassList("is-gone", _tab != Tab.Shop);
            _left.EnableInClassList("is-gone", _tab != Tab.Shop);
            _own.Show((_isPrivate, _supply.Funds, _supply.HasCard), FillOwnMoney);
            _list.EnableInClassList("is-own", _isPrivate && _tab == Tab.Shop);
            _shelves.Show((_search.Length > 0 ? null : _shelf, _supply.Packs.Count), FillShelves);
            switch (_tab)
            {
                case Tab.Requests:
                    _list.Show((_tab, KeyOf(Desk.Requests)), FillRequests);
                    break;
                case Tab.Ledger:
                    _list.Show((_tab, string.Join("\n", Desk.Entries)), FillLedger);
                    break;
                default:
                    string packs = string.Join("\n", _supply.Packs.Select(pack => $"{pack.Id} {pack.Cost} {pack.Coupon}"));
                    _list.Show((_tab, _shelf, _search, _pack, _forDepartment, _isPrivate, packs, Holder), FillPacks);
                    break;
            }

            if (Desk != null)
            {
                _side.Show((KeyOf(Desk.Cart), KeyOf(Desk.Aboard), _supply.CentComMessage, _supply.ShuttlePlace, Desk.Balance), FillShipment);
            }
            else
            {
                _side.Show((string.Join("\n", _supply.Orders.Select(order => (order.Id, order.State))), _supply.HasCard, _supply.Funds), FillOwn);
            }

            int left = _isPrivate ? _supply.Funds : Desk != null ? Desk.Balance - Desk.CartCost : int.MaxValue;
            foreach ((Label label, int cost) in _costs)
            {
                label.EnableInClassList("is-danger", cost > left);
            }

            Say();
        }

        /// <summary>What the server said last, over the title for a while.</summary>
        private void Say()
        {
            if (_supply.Answers == _heard)
            {
                return;
            }

            _heard = _supply.Answers;
            _hush?.Pause();
            _said.text = _supply.Answer;
            _said.EnableInClassList("is-danger", _supply.IsRefusal);
            _said.EnableInClassList("is-on", _supply.Answer.Length > 0);
            _hush = _said.schedule.Execute(() => _said.RemoveFromClassList("is-on"));
            _hush.ExecuteLater(SaidMs);
        }

        private void FillButton(ComputerPane pane)
        {
            if (!AtConsole)
            {
                return;
            }

            if (_supply.ShuttlePlace is CargoShuttlePlace.CentCom or CargoShuttlePlace.Station)
            {
                ComputerTap send = ComputerParts.Push(_supply.ShuttlePlace == CargoShuttlePlace.CentCom ? "Call shuttle" : "Send to CentCom",
                    () => Send(SupplyRequestsApp.SendShuttle));
                send.AddToClassList("pda-push--main");
                pane.Add(send);
            }
            else
            {
                pane.Add(ComputerParts.Text("On its way", "pda-shop__way"));
            }
        }

        private void FillTabs(ComputerPane pane)
        {
            List<string> names = new() { "Shop" };
            if (Desk != null)
            {
                names.Add(Desk.Requests.Count > 0 ? $"Requests ({Desk.Requests.Count})" : "Requests");
            }

            if (AtConsole)
            {
                names.Add("Ledger");
            }

            pane.Add(ComputerProgramParts.TabBar(names, (int)_tab, tab =>
            {
                _tab = (Tab)tab;
                Fill();
            }));
        }

        private void FillShelves(ComputerPane pane)
        {
            PullList shelves = new();
            foreach (string shelf in _supply.Packs.Select(pack => pack.Category).Distinct())
            {
                shelves.Add(ComputerProgramParts.Item(shelf == _shelf && _search.Length == 0, () =>
                {
                    _shelf = shelf;
                    _search = string.Empty;
                    _find.SetValueWithoutNotify(string.Empty);
                    Fill();
                }, ComputerParts.Text(shelf)));
            }

            pane.Add(shelves);
        }

        private void FillOwnMoney(ComputerPane pane)
        {
            pane.Add(PrivateSwitch());
            pane.Add(ComputerParts.Text(_supply.Funds >= 0 ? "You have " + ShopParts.Credits(_supply.Funds)
                : _supply.HasCard ? "This card has no account" : AskForCard, "pda-shop__funds"));
        }

        private void FillPacks(ComputerPane pane)
        {
            _costs.Clear();
            PullList packs = new();
            pane.Add(packs);
            foreach (SupplyRequestsReport.Pack pack in _supply.Packs)
            {
                bool found = _search.Length > 0
                    ? CultureInfo.InvariantCulture.CompareInfo.IndexOf(pack.Name + "\n" + pack.Contents, _search, CompareOptions.IgnoreCase) >= 0
                    : pack.Category == _shelf;
                if (!found)
                {
                    continue;
                }

                packs.Add(ShopParts.Pack(pack.Name, PriceOf(pack), OrderButton(pack), () => Toggle(pack.Id), _pack == pack.Id ? under => FillPack(under, pack) : null));
            }

            if (packs.childCount == 0)
            {
                packs.Add(ShopParts.Empty("Nothing by that name. Try something that is inside the crate."));
            }
        }

        private ComputerTap OrderButton(SupplyRequestsReport.Pack pack)
        {
            ComputerTap button = _isPrivate
                ? ComputerParts.Push("Buy", () => Buy(pack))
                : ComputerParts.Push(pack.IsGoody ? PrivateOnly : Desk != null ? "Add" : "Request", () => Order(pack));
            button.SetEnabled(_isPrivate || !pack.IsGoody);
            button.EnableInClassList("is-own", _isPrivate);
            return button;
        }

        /// <summary>What it costs whoever pays now: nothing where it can't be had. Privately, what it costs Cargo is struck out before it.</summary>
        private VisualElement PriceOf(SupplyRequestsReport.Pack pack)
        {
            VisualElement price = ComputerParts.Box("pda-pack__price");
            if (pack.IsGoody && !_isPrivate)
            {
                return price;
            }

            int paid = _isPrivate ? pack.PrivatePrice : pack.Price;
            if (paid != pack.Price)
            {
                Label was = ComputerParts.Text($"<s>{ShopParts.Credits(pack.Price)}</s>", "pda-pack__was");
                was.enableRichText = true;
                price.Add(was);
            }

            Label cost = ComputerParts.Text(ShopParts.Credits(paid));
            price.Add(cost);
            _costs.Add((cost, paid));
            return price;
        }

        private void FillPack(VisualElement under, SupplyRequestsReport.Pack pack)
        {
            ShopParts.AddContents(under, pack.Description, pack.Contents);
            if (pack.Coupon > 0)
            {
                under.Add(ComputerParts.Text($"The coupon in the console takes {pack.Coupon}% off the next one", "pda-pack__note"));
            }

            if (pack.LockedTo.Length > 0)
            {
                under.Add(ComputerParts.Text("Its crate opens for " + pack.LockedTo, "pda-pack__note"));
            }

            if (_isPrivate || pack.IsGoody)
            {
                under.Add(ComputerParts.Text(_isPrivate ? "Your account pays when it ships" : HowToBuy, "pda-pack__note"));
                return;
            }

            if (Desk == null)
            {
                TextField reason = ComputerParts.Field(_reason, CargoLedger.MaxWords, false, text => _reason = text);
                reason.textEdition.placeholder = "Why you need it";
                reason.AddToClassList("pda-pack__reason");
                under.Add(reason);
            }

            VisualElement terms = ComputerParts.Box("pda-pack__terms");
            under.Add(terms);
            if (!AtConsole && _supply.Department != Department.None)
            {
                terms.Add(ComputerParts.Choice("Cargo pays", !_forDepartment, true, () => ChargeDepartment(false)));
                terms.Add(ComputerParts.Choice(DepartmentDisplay.GetName(_supply.Department) + " pays", _forDepartment, true, () => ChargeDepartment(true)));
            }
        }

        private void FillRequests(ComputerPane pane)
        {
            PullList requests = new();
            pane.Add(requests);
            foreach (SupplyDeskReport.Line request in Desk.Requests)
            {
                VisualElement words = ComputerParts.Box("pda-ask__words");
                VisualElement head = ComputerParts.Box("pda-ask__head");
                head.Add(ComputerParts.Text(request.Amount > 1 ? $"{request.Name} ×{request.Amount}" : request.Name, "pda-ask__name"));
                head.Add(ComputerParts.Text(ShopParts.Credits(request.Price * request.Amount), "pda-side__dim"));
                words.Add(head);
                words.Add(ComputerParts.Text(request.PaidBy.Length > 0 ? $"{request.By}, from the {request.PaidBy}" : request.By, "pda-side__dim"));
                if (request.Reason.Length > 0)
                {
                    words.Add(ComputerParts.Text(request.Reason, "pda-ask__reason"));
                }

                VisualElement ask = ComputerParts.Box("pda-ask");
                ask.Add(words);
                ask.Add(ComputerParts.Push("Deny", () => Decide(request.Id, SupplyRequestsApp.Deny)));
                ComputerTap approve = ComputerParts.Push("Approve", () => Decide(request.Id, SupplyRequestsApp.Approve));
                approve.AddToClassList("pda-push--main");
                ask.Add(approve);
                requests.Add(ask);
            }

            if (Desk.Requests.Count == 0)
            {
                requests.Add(ShopParts.Empty("Nobody is waiting. What the crew asks for comes here."));
            }
            else if (Desk.Requests.Count > 1)
            {
                VisualElement end = ComputerParts.Box("pda-ask__end");
                end.Add(ComputerParts.AskingPush("Deny all", Again("deny all"), () => Send(SupplyRequestsApp.DenyAll)));
                pane.Add(end);
            }
        }

        private void FillLedger(ComputerPane pane)
        {
            PullList lines = new();
            pane.Add(lines);
            foreach ((int seconds, string text, int delta) in Desk.Entries)
            {
                VisualElement line = ComputerParts.Box("pda-book");
                line.Add(ComputerParts.Text(StationClock.At(seconds), "pda-book__time"));
                line.Add(ComputerParts.Text(text, "pda-book__text"));
                line.Add(ComputerParts.Text(delta > 0 ? "+" + delta : delta < 0 ? delta.ToString(CultureInfo.InvariantCulture) : string.Empty,
                    "pda-book__sum", delta > 0 ? "is-good" : "pda-book__out"));
                lines.Add(line);
            }

            if (Desk.Entries.Count == 0)
            {
                lines.Add(ShopParts.Empty("Nothing has happened yet."));
            }
        }

        /// <summary>The next shipment, what is aboard or what CentCom said of it, and what it all comes to.</summary>
        private void FillShipment(ComputerPane pane)
        {
            ComputerTap clear = null;
            if (Desk.Cart.Exists(line => !line.IsFixed))
            {
                clear = ComputerParts.AskingPush("Clear", "Sure?", () => Send(SupplyRequestsApp.ClearCart));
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

        /// <summary>What was ordered with this card.</summary>
        private void FillOwn(ComputerPane pane)
        {
            pane.Add(ShopParts.ColumnHead("Your orders"));
            PullList lines = new();
            pane.Add(lines);
            foreach ((int id, string name, int price, CargoOrderState state, int _) in _supply.Orders)
            {
                VisualElement line = ComputerParts.Box("pda-side__line");
                line.Add(ComputerParts.Text(name, "pda-side__name"));
                VisualElement row = ComputerParts.Box("pda-side__row");
                row.Add(ComputerParts.Clock(() => Standing(id, state), "pda-side__dim"));
                row.Add(ComputerParts.Text(ShopParts.Credits(price), "pda-side__dim"));
                line.Add(row);
                lines.Add(line);
            }

            if (_supply.Orders.Count == 0)
            {
                lines.Add(ShopParts.Empty(_supply.HasCard ? "What you ask for shows here until it arrives." : AskForCard + " to follow what you order."));
            }

            if (_supply.Funds >= 0)
            {
                VisualElement sums = ComputerParts.Box("pda-side__end");
                sums.Add(ShopParts.Sum("Your account", ShopParts.Credits(_supply.Funds)));
                pane.Add(sums);
            }
        }

        private string Standing(int id, CargoOrderState state) => state switch
        {
            CargoOrderState.Pending => "Waiting for Cargo",
            CargoOrderState.Approved => "In the next shipment",
            CargoOrderState.Shipped => "Arrives in " + ComputerParts.Minutes(Left(_supply.Orders.Find(order => order.Id == id).Seconds)),
            CargoOrderState.Denied => "Denied",
            CargoOrderState.Cancelled => "Taken out by Cargo",
            _ => "At the cargo bay",
        };

        private void Search(string words)
        {
            _search = words.Trim();
            Fill();
        }

        private void Toggle(string pack)
        {
            _pack = _pack == pack ? null : pack;
            _reason = string.Empty;
            _forDepartment = PaysFirst;
            Fill();
        }

        private void ChargeDepartment(bool department)
        {
            _forDepartment = department;
            Fill();
        }

        private void Order(SupplyRequestsReport.Pack pack)
        {
            bool isOpen = _pack == pack.Id;
            bool forDepartment = isOpen ? _forDepartment : PaysFirst;
            if (Desk != null)
            {
                string paidBy = forDepartment ? CargoOrderLines.BudgetOf(_supply.Department) : string.Empty;
                SupplyDeskReport.Line line = Desk.Cart.Find(line => !line.IsFixed && line.PaidBy == paidBy && line.Name == pack.Name && line.By == _supply.Card
                    && line.Price == pack.Price && line.Reason.Length == 0);
                if (line != null)
                {
                    line.Amount++;
                }
                else
                {
                    Desk.Cart.Add(new SupplyDeskReport.Line { Name = pack.Name, Amount = 1, Price = pack.Price, By = _supply.Card, PaidBy = paidBy, TakesMore = AtConsole });
                }

                _lit = (pack.Name, Time.realtimeSinceStartup + FlashSeconds);
                Fill();
            }

            Send(forDepartment ? SupplyRequestsApp.RequestForDepartment : SupplyRequestsApp.Request, 0,
                SupplyRequestsApp.Words(pack.Id, isOpen ? _reason : string.Empty));
        }

        private void Buy(SupplyRequestsReport.Pack pack) => Send(SupplyRequestsApp.Buy, 0, pack.Id);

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

                Fill();
            }

            Send(SupplyRequestsApp.SetAmount, order, amount.ToString(CultureInfo.InvariantCulture));
        }

        private void Decide(int order, byte action)
        {
            Desk.Requests.RemoveAll(request => request.Id == order);
            Fill();
            Send(action, order);
        }
    }
}
