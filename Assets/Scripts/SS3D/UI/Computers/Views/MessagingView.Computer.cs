using System.Linq;
using SS3D.Systems.Comms;
using SS3D.Systems.IdAccess;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// On a computer, a mail program: the conversations, or everyone who can be written to, over the open conversation. What
    /// arrives changes the list and the conversation in place.
    /// </summary>
    public sealed partial class MessagingView
    {
        private bool _showsPeople;
        private VisualElement _mail;
        private Label _count;

        private void DrawMail(ComputerPage page)
        {
            if (_with.IsNone && _messages.Conversations.Count > 0)
            {
                _with = _messages.Conversations[0].With;
            }

            VisualElement body = ComputerProgramParts.Program(page);
            _mail = ComputerParts.Box("pda-mail");
            VisualElement pane = ComputerParts.Box("pda-mail__pane");
            _count = ComputerParts.Text(string.Empty);
            body.Add(_mail);
            body.Add(pane);
            body.Add(ComputerProgramParts.Status(_count, ComputerParts.Text("Wired")));

            (string name, string job) = Other;
            VisualElement from = ComputerParts.Box("pda-mail__from");
            from.Add(ComputerParts.Text(name, "pda-mail__who"));
            from.Add(ComputerParts.Text(job, "pda-mail__job"));
            pane.Add(from);
            VisualElement thread = ComputerParts.Box("pda-mail__thread");
            pane.Add(thread);
            AddConversation(thread, name);
            pane.EnableInClassList("is-empty", _with.IsNone);
            ShowMail();
        }

        private void ShowMail()
        {
            float offset = _mail.Q<PullList>()?.Offset ?? 0f;
            _mail.Clear();
            ComputerTap other = ComputerParts.Push(_showsPeople ? "Conversations" : "New message", () =>
            {
                _showsPeople = !_showsPeople;
                ShowMail();
            });
            PullList lines = ComputerProgramParts.Table(
                _mail,
                ComputerProgramParts.Cell(string.Empty, "pda-cell--mark"),
                ComputerProgramParts.Cell(_showsPeople ? "To" : "From", "pda-cell--name"),
                ComputerProgramParts.Cell(_showsPeople ? "Job" : "Last message"),
                other);
            if (_showsPeople)
            {
                foreach ((CrewRecordId id, string name, string job) in _messages.People)
                {
                    lines.Add(MailLine("user", id, name, job, string.Empty, true));
                }
            }
            else
            {
                foreach (Conversation conversation in _messages.Conversations)
                {
                    (bool _, string time, string words) = conversation.Lines[^1];
                    lines.Add(MailLine(conversation.Unread ? "mail" : "mail-open", conversation.With, conversation.Name, words, time, conversation.Unread));
                }
            }

            lines.Offset = offset;
            int count = _messages.Conversations.Count;
            _count.text = $"{count} {(count == 1 ? "conversation" : "conversations")}, {_messages.Conversations.Count(one => one.Unread)} unread";
        }

        private VisualElement MailLine(string icon, CrewRecordId with, string name, string words, string time, bool lit)
        {
            ComputerTap line = ComputerProgramParts.Item(
                !_showsPeople && with == _with,
                () => ReadFrom(with),
                ComputerParts.Icon(icon, "pda-cell--mark"),
                ComputerProgramParts.Cell(name, "pda-cell--name"),
                ComputerProgramParts.Cell(words),
                ComputerProgramParts.Cell(time, "pda-cell--time"));
            line.EnableInClassList("is-dim", !lit);
            return line;
        }

        private void ReadFrom(CrewRecordId with)
        {
            if (_messages.Refusal != MessageRefusal.None)
            {
                Send(MessagingApp.Dismiss, RecordNumber);
            }

            _with = with;
            _showsPeople = false;
            _draft = string.Empty;
            TurnPage();
        }
    }
}
