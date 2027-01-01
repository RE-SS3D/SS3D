using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Systems.Cargo;
using SS3D.Systems.IdAccess;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>What was asked for with this card, and what Cargo sells, by category, with a page for each thing.</summary>
    public sealed class SupplyRequestsView : ComputerAppView
    {
        private SupplyRequestsReport _supply = new();
        private string _category;
        private string _pack;
        private bool _asked;

        /// <summary>The department pays rather than Cargo.</summary>
        private bool _forDepartment;
        private string _reason = string.Empty;
        private VisualElement _answer;

        /// <summary>What the card on the page being shown lets its holder do.</summary>
        private (bool HasCard, Department Department, bool HasAccount) _shownFor;

        public override string Id => SupplyRequestsApp.AppId;

        private (bool HasCard, Department Department, bool HasAccount) Holder => (_supply.HasCard, _supply.Department, _supply.Funds >= 0);

        public override bool Back()
        {
            if (_category == null)
            {
                return false;
            }

            Turn(_pack != null ? _category : null, null);
            return true;
        }

        internal static string StateOf(CargoOrderState state, int seconds) => state switch
        {
            CargoOrderState.Pending => "Waiting",
            CargoOrderState.Approved => "In cart",
            CargoOrderState.Shipped => $"{seconds} s",
            CargoOrderState.Denied => "Denied",
            CargoOrderState.Cancelled => "Cancelled",
            _ => "Delivered",
        };

        protected override void Read(BinaryReader data) => _supply = SupplyRequestsReport.Read(data);

        protected override void Refresh()
        {
            // What is being typed stays; only the answer is shown.
            if (_pack != null && _answer?.panel != null && _shownFor == Holder)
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

            (string Id, string Category, string Name, int Cost, string Description, bool IsGoody) chosen = _supply.Packs.Find(pack => pack.Id == _pack);
            if (chosen.Id != null)
            {
                DrawPack(page, chosen.Id, chosen.Name, chosen.Cost, chosen.Description, chosen.IsGoody);
            }
            else if (_category != null)
            {
                page.Title = _category;
                foreach ((string id, string _, string name, int cost, string _, bool _) in _supply.Packs.Where(pack => pack.Category == _category))
                {
                    page.AddRow(ComputerParts.Row("crate", name, cost + " cr", () => Turn(_category, id)));
                }
            }
            else
            {
                DrawHome(page);
            }
        }

        private void DrawHome(ComputerPage page)
        {
            if (_supply.Orders.Count > 0)
            {
                page.AddRow(ComputerParts.Head("Your requests"));
            }

            foreach ((int id, string name, int price, CargoOrderState state, int seconds) in _supply.Orders)
            {
                VisualElement order = ComputerParts.Box("pda-fact");
                order.Add(ComputerParts.Two(name, ComputerParts.Text($"Order #{id}, {price} cr", "pda-row__sub")));
                order.Add(ComputerParts.Text(StateOf(state, seconds), "pda-row__now"));
                page.AddRow(order);
            }

            page.AddRow(ComputerParts.Head("Ask for"));
            foreach (IGrouping<string, (string Id, string Category, string Name, int Cost, string Description, bool IsGoody)> category in _supply.Packs.GroupBy(pack => pack.Category))
            {
                string name = category.Key;
                page.AddRow(ComputerParts.Row("crate", name, category.Count().ToString(), () => Turn(name, null)));
            }
        }

        private void DrawPack(ComputerPage page, string id, string name, int cost, string description, bool isGoody)
        {
            _shownFor = Holder;
            page.Title = name;
            page.Body.AddToClassList("pda-page--padded");
            VisualElement words = ComputerParts.Box("pda-about__words");
            words.Add(ComputerParts.Text(description, "pda-about__text"));
            words.Add(ComputerParts.Text(isGoody ? $"{cost} cr, paid by yourself" : $"{cost} cr, paid when it ships", "pda-about__size"));
            VisualElement top = ComputerParts.Box("pda-about__top");
            top.Add(ComputerParts.Icon("crate", "pda-about__icon"));
            top.Add(words);
            page.Body.Add(top);

            if (_supply.HasCard && !isGoody)
            {
                DrawTerms(page);
            }

            _answer = ComputerParts.Box("pda-about__state");
            page.Body.Add(_answer);
            ShowAnswer();
            VisualElement end = ComputerParts.Box("pda-ends");
            if (_supply.HasCard)
            {
                if (_supply.Funds >= 0)
                {
                    int price = CargoLedger.PrivatePrice(cost, isGoody);
                    end.Add(ComputerParts.AskingPush($"Buy, {price} cr", $"Pay {price} cr?", () => Ask(SupplyRequestsApp.Buy, id)));
                }

                if (!isGoody)
                {
                    ComputerTap ask = ComputerParts.Push("Request", () => Ask(
                        _forDepartment ? SupplyRequestsApp.RequestForDepartment : SupplyRequestsApp.Request, SupplyRequestsApp.Words(id, _reason)));
                    ask.AddToClassList("pda-push--last");
                    end.Add(ask);
                }
            }

            page.Body.Add(end);
        }

        /// <summary>Why it is asked for, and who is to pay when that needn't be Cargo.</summary>
        private void DrawTerms(ComputerPage page)
        {
            TextField reason = ComputerParts.Field(_reason, CargoLedger.MaxWords, false, text => _reason = text);
            reason.textEdition.placeholder = "Why you need it";
            VisualElement asked = ComputerParts.Box("pda-asked");
            asked.Add(ComputerParts.Text("Reason", "pda-fact__name"));
            asked.Add(reason);
            page.Body.Add(asked);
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
            string no = !_supply.HasCard ? AskForCard + " to ask for it" : _asked ? _supply.Refusal : string.Empty;
            if (no.Length > 0)
            {
                _answer.Add(ComputerParts.Text(no, "pda-about__note", "is-danger"));
            }
            else if (_asked && _supply.Orders.Count > 0)
            {
                (int id, string _, int _, CargoOrderState state, int seconds) = _supply.Orders[0];
                _answer.Add(ComputerParts.Text(state switch
                {
                    CargoOrderState.Pending => $"Order #{id} waits for approval",
                    CargoOrderState.Approved => $"Order #{id} is in Cargo's cart",
                    CargoOrderState.Shipped => $"Order #{id} comes in {seconds} s",
                    _ => $"Order #{id}: {StateOf(state, seconds)}",
                }, "pda-about__note"));
            }
        }

        private void Turn(string category, string pack)
        {
            _category = category;
            _pack = pack;
            _asked = false;
            _forDepartment = false;
            _reason = string.Empty;
            TurnPage();
        }
    }
}
