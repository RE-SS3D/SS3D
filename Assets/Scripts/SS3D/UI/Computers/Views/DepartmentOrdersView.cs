using System.IO;
using System.Linq;
using SS3D.Systems.Cargo;
using SS3D.Systems.IdAccess;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// A computer's program for a department's free orders: a shop like Cargo's (<see cref="ShopParts"/>), where a pack costs a
    /// wait instead of money, and beside it all the department's orders, free or out of its budget: who pays and how far each is.
    /// Anyone may look; the buttons work for the card that may order.
    /// </summary>
    public sealed class DepartmentOrdersView : ComputerAppView
    {
        /// <summary>Asked for, agreed to, on the shuttle, arrived.</summary>
        private const int Steps = 4;

        private DepartmentOrdersReport _orders = new();
        private string _pack;
        private ComputerPane _top;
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
            _top = new ComputerPane("pda-shop__top");
            program.Add(_top);
            VisualElement columns = ComputerParts.Box("pda-shop__columns");
            _list = new ComputerPane("pda-shop__list");
            _side = new ComputerPane("pda-side");
            _side.AddToClassList("pda-orders__side");
            columns.Add(_list);
            columns.Add(_side);
            program.Add(columns);
            Fill();
        }

        private void Fill()
        {
            _top.Show((_orders.Wait > 0, _orders.Card, _orders.MayOrder, _orders.Refusal), FillTop);
            _list.Show((_pack, string.Join("\n", _orders.Packs), _orders.MayOrder, _orders.Wait > 0), FillPacks);
            _side.Show((_orders.MayCancel, string.Join("\n", _orders.Orders.Select(line => $"{line.Id} {line.Amount} {line.State} {line.DecidedBy}"))), FillSide);
        }

        /// <summary>What ordering here costs and who pays, and whether it can be done now.</summary>
        private void FillTop(ComputerPane pane)
        {
            VisualElement words = ComputerParts.Box("pda-orders__words");
            words.Add(ComputerParts.Text($"Free orders for {DepartmentName}", "pda-side__name"));
            string no = _orders.Card.Length == 0 ? AskForCard + " to order"
                : !_orders.MayOrder ? $"This ID card has no {DepartmentName} access"
                : _orders.Refusal;
            words.Add(no.Length > 0
                ? ComputerParts.Text(no, "pda-side__words", "is-danger")
                : ComputerParts.Text("CentCom pays. The more a crate is worth, the longer until your next one.", "pda-side__dim"));
            pane.Add(words);

            bool isReady = _orders.Wait == 0;
            pane.Add(ComputerParts.Clock(() => isReady ? "Ready to order" : "Next order in " + ComputerParts.Minutes(Left(_orders.Wait)),
                "pda-orders__ready", isReady ? "is-good" : "is-own"));
        }

        private void FillPacks(ComputerPane pane)
        {
            PullList packs = new();
            pane.Add(packs);
            foreach ((string id, string name, int wait, string description, string contents) in _orders.Packs)
            {
                ComputerTap order = ComputerParts.Push("Order", () => Send(DepartmentOrdersApp.Order, 0, id));
                order.SetEnabled(_orders.MayOrder && _orders.Wait == 0);
                VisualElement cost = ComputerParts.Box("pda-orders__cost");
                if (_orders.Wait > 0)
                {
                    cost.Add(ComputerParts.Clock(() => "WAIT " + ComputerParts.Minutes(Left(_orders.Wait)), "pda-orders__tag", "is-own"));
                }
                else
                {
                    cost.Add(ComputerParts.Text($"then {ComputerParts.Minutes(wait)} wait", "pda-side__dim"));
                    cost.Add(ComputerParts.Text("FREE", "pda-orders__tag", "is-good"));
                }

                packs.Add(ShopParts.Pack(name, cost, order, () => Toggle(id),
                    _pack == id ? under => ShopParts.AddContents(under, description, contents) : null));
            }

            if (_orders.Packs.Count == 0)
            {
                packs.Add(ShopParts.Empty($"Cargo has nothing for {DepartmentName}."));
            }
        }

        private void FillSide(ComputerPane pane)
        {
            PullList lines = new();
            pane.Add(lines);
            lines.Add(ShopParts.ColumnHead("Under way"));
            foreach (DepartmentOrdersReport.Line line in _orders.Orders.Where(line => line.IsUnderWay))
            {
                lines.Add(OrderLine(line));
            }

            if (!_orders.Orders.Exists(line => line.IsUnderWay))
            {
                lines.Add(ShopParts.Empty("Nothing is on its way."));
            }

            if (_orders.Orders.Exists(line => !line.IsUnderWay))
            {
                lines.Add(ShopParts.ColumnHead("Done"));
                foreach (DepartmentOrdersReport.Line line in _orders.Orders.Where(line => !line.IsUnderWay))
                {
                    lines.Add(OrderLine(line));
                }
            }
        }

        /// <summary>An order: what it is, who pays, and how far it is, as a bar and in words.</summary>
        private VisualElement OrderLine(DepartmentOrdersReport.Line line)
        {
            VisualElement order = ComputerParts.Box("pda-side__line");
            VisualElement head = ComputerParts.Box("pda-side__row");
            head.Add(ComputerParts.Text(line.Amount > 1 ? $"{line.Name} ×{line.Amount}" : line.Name, "pda-side__name", "pda-orders__name"));
            head.Add(ComputerParts.Text(line.IsFree ? "FREE" : ShopParts.Credits(line.Price), "pda-orders__tag", line.IsFree ? "is-good" : "is-own"));
            order.Add(head);
            order.Add(ComputerParts.Text($"#{line.Id} by {line.By}. {(line.IsFree ? "CentCom" : DepartmentName)} pays", "pda-side__dim"));

            string tone = line.State switch
            {
                CargoOrderState.Pending => "is-own",
                CargoOrderState.Denied => "is-danger",
                CargoOrderState.Cancelled => "is-off",
                CargoOrderState.Approved or CargoOrderState.Shipped => "is-on",
                _ => "is-good",
            };
            int reached = line.State switch
            {
                CargoOrderState.Pending or CargoOrderState.Cancelled => 1,
                CargoOrderState.Approved or CargoOrderState.Denied => 2,
                CargoOrderState.Shipped => 3,
                _ => Steps,
            };
            VisualElement bar = ComputerParts.Box("pda-orders__bar");
            for (int i = 0; i < Steps; i++)
            {
                VisualElement step = ComputerParts.Box("pda-orders__step");
                step.EnableInClassList(tone, i < reached);
                bar.Add(step);
            }

            order.Add(bar);
            VisualElement foot = ComputerParts.Box("pda-side__row");
            foot.Add(ComputerParts.Clock(() => Standing(line), "pda-orders__state", tone));
            if (line.IsFree && line.State == CargoOrderState.Approved && _orders.MayCancel)
            {
                ComputerTap cancel = ComputerParts.AskingPush("Cancel", "Sure?", () => Send(DepartmentOrdersApp.Cancel, line.Id));
                cancel.AddToClassList("pda-orders__cancel");
                foot.Add(cancel);
            }

            order.Add(foot);
            return order;
        }

        private string Standing(DepartmentOrdersReport.Line line)
        {
            switch (line.State)
            {
                case CargoOrderState.Pending:
                    return "Waiting for Cargo's approval";
                case CargoOrderState.Approved:
                    return line.IsFree ? "In Cargo's cart, comes with the next shuttle" : $"Approved by {line.DecidedByOrCargo}, comes with the next shuttle";
                case CargoOrderState.Denied:
                    return $"Denied by {line.DecidedByOrCargo}";
                case CargoOrderState.Cancelled:
                    return "Cancelled";
                case CargoOrderState.Shipped:
                    // What was sent last: a line drawn before that has the seconds of then.
                    float left = Left(_orders.Orders.Find(each => each.Id == line.Id).Seconds);
                    return left > 0f ? "On the shuttle, at Cargo in " + ComputerParts.Minutes(left) : "On the shuttle, docking";
                default:
                    return "Arrived at the cargo bay";
            }
        }

        private void Toggle(string pack)
        {
            _pack = _pack == pack ? null : pack;
            Fill();
        }
    }
}
