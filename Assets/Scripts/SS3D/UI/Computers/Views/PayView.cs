using System.IO;
using SS3D.Systems.Economy;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>The account of the card in the device, and a page for sending credits from it.</summary>
    public sealed class PayView : ComputerAppView
    {
        private const int AmountDigits = 7;

        private PayReport _pay = new();
        private bool _sending;
        private bool _asked;
        private string _to = string.Empty;
        private string _amount = string.Empty;
        private Label _notice;

        public override string Id => PayApp.AppId;

        public override bool Back()
        {
            if (!_sending || !_pay.HasAccount)
            {
                return false;
            }

            Turn(false);
            return true;
        }

        internal static string WhyNot(TransferResult result, int balance) => result switch
        {
            TransferResult.NoSuchAccount => "No account has that number or name",
            TransferResult.SharedName => "Several people have that name: use the account number",
            TransferResult.OwnAccount => "That is your own account",
            TransferResult.BadAmount => "Enter how many credits to send",
            TransferResult.CannotAfford => $"You have only {balance} cr",
            _ => string.Empty,
        };

        protected override void Read(BinaryReader data) => _pay = PayReport.Read(data);

        protected override void Refresh()
        {
            // What is being typed stays; only the answer is shown.
            if (!_sending || !_pay.HasAccount || _notice?.panel == null)
            {
                Redraw();
            }
            else if (_asked && _pay.Result == TransferResult.Sent)
            {
                Turn(false);
            }
            else
            {
                ShowNotice();
            }
        }

        protected override void Draw(ComputerPage page)
        {
            if (!_pay.HasAccount)
            {
                page.Body.Add(ComputerParts.Prompt("Insert an ID card with a bank account"));
            }
            else if (_sending)
            {
                DrawSending(page);
            }
            else
            {
                DrawAccount(page);
            }
        }

        private void DrawAccount(ComputerPage page)
        {
            page.AddRow(ComputerParts.Fact("Account", $"{_pay.Holder}, #{_pay.Number}"));
            page.AddRow(ComputerParts.Fact("Balance", $"{_pay.Balance} cr"));
            page.AddRow(ComputerParts.Row("card", "Send credits", null, () => Turn(true)));
            page.AddRow(ComputerParts.Head("History"));
            foreach ((int delta, string reason) in _pay.History)
            {
                VisualElement line = ComputerParts.Box("pda-fact", "pda-fact--crew");
                line.Add(ComputerParts.Text(reason, "pda-row__name"));
                line.Add(ComputerParts.Text(delta > 0 ? $"+{delta} cr" : $"{delta} cr", "pda-row__now"));
                page.AddRow(line);
            }
        }

        private void DrawSending(ComputerPage page)
        {
            page.Title = "Send credits";
            page.Body.AddToClassList("pda-page--padded");
            page.Body.Add(Asked("To", "Name or account number", ComputerParts.Field(_to, PayApp.NameLength, false, text => _to = text)));
            page.Body.Add(Asked("Credits", $"Up to {_pay.Balance}", ComputerParts.Field(_amount, AmountDigits, false, text => _amount = text)));
            _notice = ComputerParts.Text(string.Empty, "pda-about__note", "is-danger");
            VisualElement state = ComputerParts.Box("pda-about__state");
            state.Add(_notice);
            page.Body.Add(state);

            VisualElement end = ComputerParts.Box("pda-ends");
            ComputerTap send = ComputerParts.Push("Send", SendCredits);
            send.AddToClassList("pda-push--last");
            end.Add(send);
            page.Body.Add(end);
            ShowNotice();
        }

        private static VisualElement Asked(string name, string hint, TextField field)
        {
            field.textEdition.placeholder = hint;
            VisualElement line = ComputerParts.Box("pda-asked");
            line.Add(ComputerParts.Text(name, "pda-fact__name"));
            line.Add(field);
            return line;
        }

        private void ShowNotice() => _notice.text = _asked ? WhyNot(_pay.Result, _pay.Balance) : string.Empty;

        private void SendCredits()
        {
            _asked = true;
            Send(PayApp.Send, int.TryParse(_amount.Trim(), out int amount) ? amount : 0, _to);
            ShowNotice();
        }

        private void Turn(bool sending)
        {
            _sending = sending;
            _asked = false;
            _to = string.Empty;
            _amount = string.Empty;
            TurnPage();
        }
    }
}
