using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Systems.Cargo;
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

        public override string Id => SupplyRequestsApp.AppId;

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
            CargoOrderState.Approved => $"{seconds} s",
            CargoOrderState.Denied => "Denied",
            _ => "Delivered",
        };

        protected override void Read(BinaryReader data) => _supply = SupplyRequestsReport.Read(data);

        protected override void Draw(ComputerPage page)
        {
            if (_supply.Packs.Count == 0)
            {
                page.Body.Add(ComputerParts.Prompt("Cargo isn't taking requests"));
                return;
            }

            (string Id, string Category, string Name, int Cost, string Description) chosen = _supply.Packs.Find(pack => pack.Id == _pack);
            if (chosen.Id != null)
            {
                DrawPack(page, chosen.Id, chosen.Name, chosen.Cost, chosen.Description);
            }
            else if (_category != null)
            {
                page.Title = _category;
                foreach ((string id, string _, string name, int cost, string _) in _supply.Packs.Where(pack => pack.Category == _category))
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

            foreach ((int id, string name, int cost, CargoOrderState state, int seconds) in _supply.Orders)
            {
                VisualElement order = ComputerParts.Box("pda-fact");
                order.Add(ComputerParts.Two(name, ComputerParts.Text($"Order #{id}, {cost} cr", "pda-row__sub")));
                order.Add(ComputerParts.Text(StateOf(state, seconds), "pda-row__now"));
                page.AddRow(order);
            }

            page.AddRow(ComputerParts.Head("Ask for"));
            foreach (IGrouping<string, (string Id, string Category, string Name, int Cost, string Description)> category in _supply.Packs.GroupBy(pack => pack.Category))
            {
                string name = category.Key;
                page.AddRow(ComputerParts.Row("crate", name, category.Count().ToString(), () => Turn(name, null)));
            }
        }

        private void DrawPack(ComputerPage page, string id, string name, int cost, string description)
        {
            page.Title = name;
            page.Body.AddToClassList("pda-page--padded");
            VisualElement words = ComputerParts.Box("pda-about__words");
            words.Add(ComputerParts.Text(description, "pda-about__text"));
            words.Add(ComputerParts.Text($"{cost} cr, once Cargo approves it", "pda-about__size"));
            VisualElement top = ComputerParts.Box("pda-about__top");
            top.Add(ComputerParts.Icon("crate", "pda-about__icon"));
            top.Add(words);
            page.Body.Add(top);

            VisualElement state = ComputerParts.Box("pda-about__state");
            string no = !_supply.HasCard ? "Insert an ID card to ask for it" : _asked ? _supply.Refusal : string.Empty;
            if (no.Length > 0)
            {
                state.Add(ComputerParts.Text(no, "pda-about__note", "is-danger"));
            }
            else if (_asked && _supply.Orders.Count > 0)
            {
                state.Add(ComputerParts.Text($"Order #{_supply.Orders[0].Id} waits for approval", "pda-about__note"));
            }

            page.Body.Add(state);
            VisualElement end = ComputerParts.Box("pda-ends");
            if (_supply.HasCard)
            {
                ComputerTap ask = ComputerParts.Push("Request", () =>
                {
                    _asked = true;
                    Send(SupplyRequestsApp.Request, 0, id);
                });
                ask.AddToClassList("pda-push--last");
                end.Add(ask);
            }

            page.Body.Add(end);
        }

        private void Turn(string category, string pack)
        {
            _category = category;
            _pack = pack;
            _asked = false;
            TurnPage();
        }
    }
}
