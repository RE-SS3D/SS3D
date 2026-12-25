using System.IO;
using System.Linq;
using SS3D.Systems.Comms;
using SS3D.Systems.IdAccess;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// The conversations, the newest first; everyone who can be written to; and one conversation with a line to write in.
    /// What arrives goes into an open conversation without touching what is being typed.
    /// </summary>
    public sealed partial class MessagingView : ComputerAppView
    {
        private enum Page
        {
            Conversations,
            People,
            Conversation,
        }

        private MessagingReport _messages = new();
        private Page _page;
        private Page _cameFrom;
        private CrewRecordId _with;
        private string _draft = string.Empty;

        // The open conversation's parts, changed in place.
        private PullList _lines;
        private TextField _field;
        private ComputerTap _send;
        private Label _notice;
        private int _shownLines;

        public override string Id => MessagingApp.AppId;

        protected override bool ShowsDevice => true;

        private Conversation Open => _messages.Conversations.FirstOrDefault(conversation => conversation.With == _with);

        public override bool Back()
        {
            if (!Device.HasCard || _page == Page.Conversations)
            {
                return false;
            }

            Turn(_page == Page.Conversation ? _cameFrom : Page.Conversations);
            return true;
        }

        protected override void Read(BinaryReader data) => _messages = MessagingReport.Read(data);

        protected override void Refresh()
        {
            // Without the card the page itself has to go.
            if (OnComputer && Device.HasCard && _lines?.panel != null)
            {
                ShowMail();
                ShowConversation();
            }
            else if (_page == Page.Conversation && Device.HasCard && _lines?.panel != null)
            {
                ShowConversation();
            }
            else
            {
                Redraw();
            }
        }

        protected override void Draw(ComputerPage page)
        {
            _lines = null;
            if (!Device.HasCard)
            {
                page.Body.Add(ComputerParts.Prompt("Insert an ID card to read messages"));
            }
            else if (OnComputer)
            {
                DrawMail(page);
            }
            else if (_page == Page.Conversation)
            {
                DrawConversation(page);
            }
            else if (_page == Page.People)
            {
                DrawPeople(page);
            }
            else
            {
                DrawConversations(page);
            }
        }

        private void DrawConversations(ComputerPage page)
        {
            page.AddRow(ComputerParts.Row("pencil", "New message", null, () => Turn(Page.People)));
            foreach (Conversation conversation in _messages.Conversations)
            {
                (bool _, string time, string words) = conversation.Lines[^1];
                VisualElement row = ComputerParts.Row(conversation.Unread ? "mail" : "mail-open", conversation.Name, words, time,
                    () => Turn(Page.Conversation, conversation.With));
                row.EnableInClassList("is-unread", conversation.Unread);
                page.AddRow(row);
            }
        }

        private void DrawPeople(ComputerPage page)
        {
            page.Title = "New message";
            foreach ((CrewRecordId id, string name, string job) in _messages.People)
            {
                page.AddRow(ComputerParts.Row("user", name, job, () => Turn(Page.Conversation, id)));
            }

            if (_messages.People.Count == 0)
            {
                page.AddRow(ComputerParts.Head("Nobody to write to"));
            }
        }

        private void DrawConversation(ComputerPage page)
        {
            (string name, _) = Other;
            page.Title = name;
            page.Body.AddToClassList("pda-page--padded");
            AddConversation(page.Body, name);
        }

        /// <summary>The open conversation and the line to write in, with nothing in the first when they haven't written yet.</summary>
        private void AddConversation(VisualElement into, string name)
        {
            _lines = new PullList("pda-thread");
            _lines.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => _lines.ShowEnd());
            _shownLines = 0;
            _notice = ComputerParts.Text(string.Empty, "pda-thread__notice");

            _field = ComputerParts.Field(_draft, MessagingApp.MessageLength, false, text => _draft = text);
            _field.textEdition.placeholder = "Message " + name;
            _field.RegisterCallback<KeyDownEvent>(HandleKey, TrickleDown.TrickleDown);
            _send = ComputerParts.Push("Send", SendDraft);
            VisualElement compose = ComputerParts.Box("pda-compose");
            compose.Add(_field);
            compose.Add(_send);

            into.Add(_lines);
            into.Add(_notice);
            into.Add(compose);
            ShowConversation();
        }

        private void ShowConversation()
        {
            Conversation open = Open;
            int count = open != null ? open.Lines.Count : 0;

            // A full conversation drops its oldest line for each new one, so it is written again.
            if (count < _shownLines || count == Conversation.MaxLines)
            {
                _lines.Clear();
                _shownLines = 0;
            }

            for (; _shownLines < count; _shownLines++)
            {
                (bool mine, string time, string words) = open.Lines[_shownLines];
                VisualElement line = ComputerParts.Box("pda-line");
                line.EnableInClassList("is-mine", mine);
                line.Add(ComputerParts.Text(time, "pda-line__time"));
                line.Add(ComputerParts.Text(words, "pda-line__words"));
                _lines.Add(line);
            }

            if (open is { Unread: true })
            {
                Send(MessagingApp.MarkRead, RecordNumber);
            }

            bool sent = _messages.Refusal == MessageRefusal.None;
            _notice.text = !Device.HasSignal ? "No signal: can't send" : sent ? string.Empty : WhyNot(_messages.Refusal);
            _notice.EnableInClassList("is-gone", _notice.text.Length == 0);
            _send.SetEnabled(Device.HasSignal);

            // What was typed stays until it has gone.
            if (sent && count > 0 && open.Lines[^1].Mine && open.Lines[^1].Words == _draft.Trim())
            {
                _draft = string.Empty;
                _field.SetValueWithoutNotify(string.Empty);
            }
        }

        /// <summary>Who the open conversation is with, whether or not there is one yet.</summary>
        private (string Name, string Job) Other
        {
            get
            {
                if (Open != null)
                {
                    return (Open.Name, Open.Job);
                }

                (CrewRecordId _, string name, string job) = _messages.People.Find(person => person.Id == _with);
                return (name ?? string.Empty, job ?? string.Empty);
            }
        }

        private int RecordNumber => unchecked((int)_with.Value);

        private static string WhyNot(MessageRefusal refusal) => refusal switch
        {
            MessageRefusal.NoSignal => "No signal: can't send",
            MessageRefusal.TooSoon => "Too fast: send it again",
            _ => "Not delivered: their PDA can't be reached",
        };

        private void HandleKey(KeyDownEvent evt)
        {
            if (evt.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
            {
                evt.StopPropagation();
                SendDraft();
            }
        }

        private void SendDraft()
        {
            if (Device.HasSignal && !string.IsNullOrWhiteSpace(_draft))
            {
                Send(MessagingApp.Send, RecordNumber, _draft);
            }
        }

        private void Turn(Page page, CrewRecordId with = default)
        {
            if (page == Page.Conversation)
            {
                _cameFrom = _page;
            }
            else if (_messages.Refusal != MessageRefusal.None)
            {
                Send(MessagingApp.Dismiss, RecordNumber);
            }

            _page = page;
            _with = with;
            _draft = string.Empty;
            TurnPage();
        }
    }
}
