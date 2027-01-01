using System.IO;
using SS3D.Systems.Cargo;
using SS3D.Systems.IdAccess;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// A computer's program for a department's free orders: a shop like Cargo's (<see cref="ShopParts"/>), where a pack costs a
    /// wait instead of money, and beside it what is on its way and how long the wait still is. Anyone may look; the buttons work
    /// for the card that may order.
    /// </summary>
    public sealed class DepartmentOrdersView : ComputerAppView
    {
        private DepartmentOrdersReport _orders = new();
        private string _pack;
        private ComputerPane _list;
        private ComputerPane _side;

        public override string Id => DepartmentOrdersApp.AppId;

        private string DepartmentName => DepartmentDisplay.GetName(_orders.Department);

        protected override void Read(BinaryReader data) => _orders = DepartmentOrdersReport.Read(data);

        protected override void Refresh()
        {
            if (_list?.panel != null && _orders.Department != Department.None)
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
            if (_orders.Department == Department.None)
            {
                page.Body.Add(ComputerParts.Prompt("This computer isn't set up for a department"));
                return;
            }

            VisualElement program = ComputerProgramParts.Program(page);
            program.AddToClassList("pda-shop");
            VisualElement columns = ComputerParts.Box("pda-shop__columns");
            _list = new ComputerPane("pda-shop__list");
            _side = new ComputerPane("pda-side");
            columns.Add(_list);
            columns.Add(_side);
            program.Add(columns);
            Fill();
        }

        private void Fill()
        {
            _list.Show((_pack, string.Join("\n", _orders.Packs), _orders.MayOrder, _orders.Wait > 0), FillPacks);
            _side.Show((_orders.OnItsWay.Id, _orders.OnItsWay.Seconds == DepartmentOrdersReport.InCart, _orders.Wait > 0, _orders.Card,
                _orders.MayOrder, _orders.MayCancel, _orders.Refusal), FillSide);
        }

        private void FillPacks(ComputerPane pane)
        {
            PullList packs = new();
            pane.Add(packs);
            foreach ((string id, string name, int wait, string description, string contents) in _orders.Packs)
            {
                ComputerTap order = ComputerParts.Push("Order", () => Send(DepartmentOrdersApp.Order, 0, id));
                order.SetEnabled(_orders.MayOrder && _orders.Wait == 0);
                packs.Add(ShopParts.Pack(name, ComputerParts.Text(ComputerParts.Minutes(wait) + " wait"), order, () => Toggle(id),
                    _pack == id ? under => ShopParts.AddContents(under, description, contents) : null));
            }

            if (_orders.Packs.Count == 0)
            {
                packs.Add(ShopParts.Empty($"Cargo has nothing for {DepartmentName}."));
            }
        }

        private void FillSide(ComputerPane pane)
        {
            pane.Add(ShopParts.ColumnHead(DepartmentName));
            VisualElement words = ComputerParts.Box("pda-side__body");
            pane.Add(words);
            (int id, string name, string by, int seconds) = _orders.OnItsWay;
            bool inCart = seconds == DepartmentOrdersReport.InCart;
            if (id == 0)
            {
                words.Add(ComputerParts.Text("Free of charge. Cargo brings the crate here, and it opens nowhere else. A cheaper one means a shorter wait.",
                    "pda-side__words"));
            }
            else
            {
                words.Add(ComputerParts.Text(name, "pda-side__name"));
                words.Add(ComputerParts.Text($"Order #{id} by {by}", "pda-side__dim"));
                words.Add(ComputerParts.Clock(() => Standing(inCart), "pda-side__words"));
                if (_orders.MayCancel && inCart)
                {
                    words.Add(ComputerParts.AskingPush("Cancel order", Again("cancel"), () => Send(DepartmentOrdersApp.Cancel, id)));
                }
            }

            string no = _orders.Card.Length == 0 ? AskForCard + " to order"
                : !_orders.MayOrder ? $"This ID card has no {DepartmentName} access"
                : _orders.Refusal;
            if (no.Length > 0)
            {
                words.Add(ComputerParts.Text(no, "pda-side__words", "is-danger"));
            }

            VisualElement end = ComputerParts.Box("pda-side__end");
            end.Add(ComputerParts.Text("Next order", "pda-side__dim"));
            end.Add(ComputerParts.Clock(() => _orders.Wait > 0 ? "in " + ComputerParts.Minutes(Left(_orders.Wait)) : "Ready", "pda-side__clock"));
            pane.Add(end);
        }

        private string Standing(bool inCart)
        {
            float left = Left(_orders.OnItsWay.Seconds);
            return inCart ? "Waiting for Cargo to call the shuttle" : left > 0f ? "With Cargo in " + ComputerParts.Minutes(left) : "At Cargo any moment";
        }

        private void Toggle(string pack)
        {
            _pack = _pack == pack ? null : pack;
            Fill();
        }
    }
}
