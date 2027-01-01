using System.IO;
using SS3D.Systems.Cargo;
using SS3D.Systems.IdAccess;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// A computer's program for a department's free orders: what is on its way, what there is with the wait each one costs,
    /// and the one picked with its button. Anyone may look; the button is there for the card that may order.
    /// </summary>
    public sealed class DepartmentOrdersView : ComputerAppView
    {
        private DepartmentOrdersReport _orders = new();
        private string _pack;

        public override string Id => DepartmentOrdersApp.AppId;

        /// <summary>"7:24".</summary>
        internal static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

        protected override void Read(BinaryReader data) => _orders = DepartmentOrdersReport.Read(data);

        protected override void Draw(ComputerPage page)
        {
            if (_orders.Department == Department.None)
            {
                page.Body.Add(ComputerParts.Prompt("This computer isn't set up for a department"));
                return;
            }

            VisualElement body = ComputerProgramParts.Program(page);
            if (_orders.OnItsWay.Id != 0)
            {
                body.Add(OnItsWay());
            }

            DrawPacks(body);
            DrawPicked(body);
            body.Add(ComputerProgramParts.Status(
                ComputerParts.Text(DepartmentDisplay.GetName(_orders.Department)),
                ComputerParts.Text(_orders.Card.Length > 0 ? "ID: " + _orders.Card : "No ID card"),
                ComputerParts.Text(_orders.Wait > 0 ? "Next order in " + Clock(_orders.Wait) : "Ready to order")));
        }

        private VisualElement OnItsWay()
        {
            (int id, string name, string by, int seconds) = _orders.OnItsWay;
            VisualElement order = ComputerParts.Box("pda-fact", "pda-order");
            order.Add(ComputerParts.Two(seconds == DepartmentOrdersReport.InCart ? $"{name} is ordered" : $"{name} is on its way", ComputerParts.Text(
                $"Order #{id} by {by}, {(seconds == DepartmentOrdersReport.InCart ? "waiting for Cargo to send for it" : seconds > 0 ? $"with Cargo in {Clock(seconds)}" : "at Cargo any moment")}", "pda-row__sub")));
            if (_orders.MayCancel && seconds == DepartmentOrdersReport.InCart)
            {
                order.Add(ComputerParts.AskingPush("Cancel order", Again("cancel"), () => Send(DepartmentOrdersApp.Cancel, id)));
            }

            return order;
        }

        private void DrawPacks(VisualElement body)
        {
            PullList packs = ComputerProgramParts.Table(
                body,
                ComputerProgramParts.Cell("Free of charge"),
                ComputerProgramParts.Cell("Wait after it", "pda-cell--state"));
            foreach ((string id, string name, int wait, string _, string _) in _orders.Packs)
            {
                packs.Add(ComputerProgramParts.Item(
                    id == _pack,
                    () => Pick(id),
                    ComputerProgramParts.Cell(name),
                    ComputerProgramParts.Cell(Clock(wait), "pda-cell--state")));
            }

            if (_orders.Packs.Count == 0)
            {
                packs.Add(ComputerParts.Prompt($"Cargo has nothing for {DepartmentDisplay.GetName(_orders.Department)}"));
            }
        }

        private void DrawPicked(VisualElement body)
        {
            VisualElement picked = ComputerParts.Box("pda-install__app", "pda-order__pack");
            VisualElement words = ComputerParts.Box("pda-install__words");
            picked.Add(words);
            body.Add(picked);

            (string id, string name, int _, string description, string contents) = _orders.Packs.Find(pack => pack.Id == _pack);
            if (id == null)
            {
                words.Add(ComputerParts.Text("Cargo brings the crate here, and it opens nowhere else. A cheaper one means a shorter wait.", "pda-install__text"));
                AddNote(words);
                return;
            }

            words.Add(ComputerParts.Text(name, "pda-install__name"));
            words.Add(ComputerParts.Text(description, "pda-install__text"));
            words.Add(ComputerParts.Text(contents, "pda-order__contents"));
            AddNote(words);
            VisualElement end = ComputerParts.Box("pda-install__end");
            ComputerTap order = ComputerParts.Push("Order", () => Send(DepartmentOrdersApp.Order, 0, id));
            order.SetEnabled(_orders.MayOrder && _orders.Wait == 0);
            end.Add(order);
            picked.Add(end);
        }

        /// <summary>Why nothing can be ordered, or was.</summary>
        private void AddNote(VisualElement words)
        {
            string no = _orders.Card.Length == 0 ? AskForCard + " to order"
                : !_orders.MayOrder ? $"This ID card has no {DepartmentDisplay.GetName(_orders.Department)} access"
                : _orders.Refusal;
            if (no.Length > 0)
            {
                words.Add(ComputerParts.Text(no, "pda-about__note", "is-danger"));
            }
        }

        private void Pick(string pack)
        {
            _pack = pack;
            Redraw();
        }
    }
}
