using System.IO;
using SS3D.Systems.Cargo.Bounties;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// The bounty terminal's program: a tab for the bounty of the card in the computer, or the three to pick from, and one for
    /// the station's list. The pad's buttons are over both, and what it last had to say is under them.
    /// </summary>
    public sealed class BountiesView : ComputerAppView
    {
        private const int Personal = 0;

        private static readonly string[] TabNames = { "Personal Bounties", "Station Bounties" };

        private BountiesReport _bounties = new();
        private int _tab;
        private string _picked;

        public override string Id => BountiesApp.AppId;

        protected override void Read(BinaryReader data) => _bounties = BountiesReport.Read(data);

        protected override void Draw(ComputerPage page)
        {
            VisualElement body = ComputerProgramParts.Program(page);
            VisualElement sheet = ComputerProgramParts.Tabs(body, TabNames, _tab, OpenTab);
            sheet.AddToClassList("pda-bounty");
            if (_tab == Personal)
            {
                DrawPersonal(sheet);
            }
            else
            {
                DrawStation(sheet);
            }

            body.Add(ComputerParts.Text(_bounties.Status, "pda-bounty__report"));
            body.Add(ComputerProgramParts.Status(
                ComputerParts.Text(_bounties.HasPad ? "Pad: Online" : "Pad: Not Found"),
                ComputerParts.Text(_bounties.Card.Length > 0 ? "ID: " + _bounties.Card : "No ID card"),
                ComputerParts.Text(_bounties.Served == 1 ? "1 bounty served!" : $"{_bounties.Served} bounties served!")));
        }

        private static ComputerTap Button(VisualElement into, string text, bool enabled, System.Action tapped)
        {
            ComputerTap button = ComputerParts.Push(text, tapped);
            button.SetEnabled(enabled);
            into.Add(button);
            return button;
        }

        private void DrawPersonal(VisualElement sheet)
        {
            bool card = _bounties.Card.Length > 0;
            bool has = _bounties.Current.Name.Length > 0;
            VisualElement acts = ComputerParts.Box("pda-bounty__acts");
            sheet.Add(acts);
            Button(acts, "Check Contents", card && _bounties.HasPad && !_bounties.Sending, () => Send(BountiesApp.Check, 0));
            AddSend(acts, "Send Goods", card && has, 0);
            Button(acts, _bounties.Wait > 0 ? "New bounty in " + DepartmentOrdersView.Clock(_bounties.Wait) : has ? "Replace Bounty" : "New Bounty",
                card && _bounties.HasPad && _bounties.Wait == 0, () => Send(BountiesApp.Offer, 0));

            if (!card)
            {
                sheet.Add(ComputerParts.Prompt("Welcome valued employee. To begin, wear your ID or insert it into the console."));
                return;
            }

            if (_bounties.Choices.Count > 0)
            {
                acts.Add(ComputerParts.Text("Please Select a Bounty:", "pda-bounty__ask"));
                PullList cards = new("pda-bounty__cards");
                sheet.Add(cards);
                for (int i = 0; i < _bounties.Choices.Count; i++)
                {
                    int choice = i;
                    BountiesReport.Offer offer = _bounties.Choices[i];
                    ComputerTap pick = new(() => Send(BountiesApp.Pick, choice), "pda-bounty__card");
                    VisualElement head = ComputerParts.Box("pda-bounty__head");
                    head.Add(ComputerParts.Text(offer.Name, "pda-bounty__name"));
                    head.Add(ComputerParts.Text($"Payout: {offer.Payout} cr", "pda-bounty__pay"));
                    pick.Add(head);
                    pick.Add(ComputerParts.Text(offer.Description, "pda-bounty__text"));
                    cards.Add(pick);
                }

                return;
            }

            VisualElement info = ComputerProgramParts.Group("Bounty Info");
            info.AddToClassList("pda-bounty__info");
            sheet.Add(info);
            if (!has)
            {
                info.Add(ComputerParts.Text("N/A, please add a new bounty.", "pda-bounty__text"));
                return;
            }

            info.Add(ComputerParts.Text(_bounties.Current.Name, "pda-bounty__name"));
            info.Add(ComputerParts.Text(_bounties.Current.Description, "pda-bounty__text"));
            info.Add(ComputerParts.Text("Quantity: " + _bounties.Current.Quantity, "pda-bounty__text"));
            info.Add(ComputerParts.Text($"Value: {_bounties.Current.Payout} cr", "pda-bounty__pay"));
        }

        private void DrawStation(VisualElement sheet)
        {
            if (!_bounties.HasList)
            {
                VisualElement start = ComputerParts.Box("pda-bounty__acts");
                Button(start, "Update List", true, () => Send(BountiesApp.StartList, 0));
                sheet.Add(start);
                sheet.Add(ComputerParts.Prompt("Update the list to see what Central Command asks of the station."));
                return;
            }

            BountiesReport.Offer picked = _bounties.Station.Find(offer => offer.Name == _picked);
            VisualElement acts = ComputerParts.Box("pda-bounty__acts");
            sheet.Add(acts);
            Button(acts, "Printout List", true, () => Send(BountiesApp.Print, 0));
            AddSend(acts, "Send & Claim", _bounties.Card.Length > 0 && _bounties.Station.Count > 0, 1);

            PullList list = ComputerProgramParts.Table(
                sheet,
                ComputerProgramParts.Cell("Bounty"),
                ComputerProgramParts.Cell("Shipped", "pda-cell--state"),
                ComputerProgramParts.Cell("Reward", "pda-cell--state"));
            foreach (BountiesReport.Offer offer in _bounties.Station)
            {
                string name = offer.Name;
                list.Add(ComputerProgramParts.Item(
                    name == _picked,
                    () => PickLine(name),
                    ComputerProgramParts.Cell(offer.HighPriority ? "! " + name : name),
                    ComputerProgramParts.Cell(offer.Quantity, "pda-cell--state"),
                    ComputerProgramParts.Cell($"{offer.Reward} cr", "pda-cell--state")));
            }

            VisualElement info = ComputerProgramParts.Group("Bounty Info");
            info.AddToClassList("pda-bounty__info");
            sheet.Add(info);
            info.Add(ComputerParts.Text(picked == null ? "Please select a bounty from the list." : picked.Description, "pda-bounty__text"));
            if (picked != null)
            {
                info.Add(ComputerParts.Text($"Reward: {picked.Reward} Credits. You'll receive a cut of {picked.Payout} Credits.", "pda-bounty__pay"));
            }
        }

        /// <summary>Sends what is on the pad, or stops it while it charges.</summary>
        private void AddSend(VisualElement acts, string text, bool may, int forStation)
        {
            if (_bounties.Sending)
            {
                Button(acts, "Stop Sending", true, () => Send(BountiesApp.Stop, 0));
            }
            else
            {
                Button(acts, text, may && _bounties.HasPad, () => Send(BountiesApp.Send, forStation));
            }
        }

        private void OpenTab(int tab)
        {
            _tab = tab;
            Redraw();
        }

        private void PickLine(string name)
        {
            _picked = name;
            Redraw();
        }
    }
}
