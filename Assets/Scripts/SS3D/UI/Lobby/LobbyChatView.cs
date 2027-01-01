using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Permissions;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.UI;
using SS3D.Systems.Inputs;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// The lobby's and the Escape menu's Chat tab (comms.md §7): one log of every out-of-character channel the player can
    /// read and, in a round, what they heard and saw done, channel buttons that pick where a line goes, and a one-line composer. Admin chat is shown only to admins; the server
    /// accepts it only from them. Compact (owner, 2026-12-04): no channel column (OOC is unlabelled; LOOC and Admin
    /// lines carry a tag and a 2 px edge in their colour), no help line, an icon Send. The log follows new lines while
    /// the reader is at its end (<see cref="LobbyChatFollow"/>); further up it stays put and a pill counts what came in.
    /// </summary>
    public sealed class LobbyChatView
    {
        /// <summary>
        /// More lines than this arriving in one snapshot are a history replay (connecting, the admin log), not someone
        /// speaking: they appear without sliding in.
        /// </summary>
        private const int MaxSlidingLines = 4;

        /// <summary>Lines arriving together slide in this far apart.</summary>
        private const long SlideStepMilliseconds = 60;

        private readonly InputTextEntryScope _textEntry;
        private readonly ScrollView _log;
        private readonly LobbyChatFollow _follow = new();
        // "N new messages", at the log's bottom while lines arrived with the reader further up.
        private readonly Button _newPill;
        private readonly Label _newLabel;
        private readonly TextField _input;
        private readonly Button _adminChannel;
        // Players write to the admins on admin help; admins answer with /pm in the round, or click the line.
        private readonly Button _helpChannel;
        private readonly VisualElement _composer;
        private readonly Dictionary<OocChannel, Button> _channels = new();
        private OocChannel _channel = OocChannel.Ooc;
        private OocChatMessage[] _messages = Array.Empty<OocChatMessage>();
        private int _version = -1;
        private bool _admin;
        private bool _connected;
        /// <summary>A real snapshot has been painted; lines added after it are news and slide in.</summary>
        private bool _painted;
        /// <summary>"No messages yet." while the log shows no line; the first line replaces it.</summary>
        private Label _empty;

        public event Action<OocChannel, string> Submitted;

        public VisualElement Root { get; }

        public LobbyChatView(InputTextEntryScope textEntry)
        {
            _textEntry = textEntry;
            Root = LobbyUi.Box("lobby-chat");
            Root.name = "chat";

            // The log and the pill over its bottom edge share a frame, so the pill floats on the log, not on the panel.
            VisualElement frame = LobbyUi.Box("lobby-chat__frame");
            Root.Add(frame);
            _log = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _log.name = "chat-log";
            _log.AddToClassList("lobby-chat__log");
            frame.Add(_log);

            // A full-width host centres the pill with flex: translate -50% goes stale when the label's text changes.
            VisualElement pillHost = LobbyUi.Box("lobby-chat__new-host");
            pillHost.pickingMode = PickingMode.Ignore;
            _newPill = new Button(JumpToBottom) { name = "chat-new", tooltip = "Jump to the newest line" };
            _newPill.AddToClassList("lobby-chat__new");
            _newPill.Add(LobbyUi.Icon("arrow-down"));
            _newLabel = LobbyUi.Text(string.Empty, "lobby-chat__new-label");
            _newPill.Add(_newLabel);
            pillHost.Add(_newPill);
            frame.Add(pillHost);

            // Whether to follow is what the reader did, not a measurement after a line was added: the new row's layout
            // lands a frame later, so a measurement then sees a log one line short of its end. Scrolling (the reader's, or
            // the clamp after a rebuild) is the only thing that changes it; layout growth just re-pins a following log.
            _log.verticalScroller.valueChanged += OnScrolled;
            _log.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => OnLayout());
            _log.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => OnLayout());
            // Opening the tab goes to the newest line: LobbyView calls Opened on a real switch. Not AttachToPanelEvent,
            // because ShowTab also re-adds the content on a same-tab repaint (Last Round, admin status), and a reader
            // scrolled up would lose their place.

            // The channels over the field, so the field keeps the narrow panel's width; the field's edge and the
            // chosen channel take the channel's colour (lobby-chat__composer--<channel>).
            _composer = LobbyUi.Box("lobby-chat__composer");
            _composer.AddToClassList("lobby-chat__composer--stacked");
            VisualElement composer = _composer;
            VisualElement channels = LobbyUi.Box("lobby-chat__composer-row");
            composer.Add(channels);
            AddChannel(channels, OocChannel.Ooc, "OOC");
            AddChannel(channels, OocChannel.Looc, "LOOC");
            _adminChannel = AddChannel(channels, OocChannel.Admin, "Admin");
            _helpChannel = AddChannel(channels, OocChannel.Help, "Admin help");
            VisualElement line = LobbyUi.Box("lobby-chat__composer-row");
            line.AddToClassList("lobby-chat__composer-row--field");
            composer.Add(line);
            _adminChannel.style.display = DisplayStyle.None;

            _input = new TextField { name = "chat-input", maxLength = OocChatRules.MaxLength, label = string.Empty };
            _input.AddToClassList("lobby-chat__input");
            if (_input.textEdition != null) _input.textEdition.hidePlaceholderOnFocus = true;
            // TrickleDown: a real Return targets the inner text element, which consumes it before it bubbles to the field.
            // Enter arrives as two key events, the key and then its '\n' character. A single-line field ends its edit on
            // the character (focus moves to the field's root and typing stops), so both are taken here; the second
            // Send finds the field empty.
            _input.RegisterCallback<KeyDownEvent>(evt =>
            {
                bool enterKey = evt.keyCode is KeyCode.Return or KeyCode.KeypadEnter;
                bool enterCharacter = evt.keyCode == KeyCode.None && evt.character is '\n' or '\r' or '\u0003';
                if (!enterKey && !enterCharacter) return;
                Send();
                evt.StopPropagation();
            }, TrickleDown.TrickleDown);
            // While typing, Enter's navigation submit has nothing to do either (on the field's root, it starts an edit).
            _input.RegisterCallback<NavigationSubmitEvent>(evt =>
            {
                if (evt.target != _input) evt.StopPropagation();
            }, TrickleDown.TrickleDown);
            LobbyUi.EditorInput(_input);
            LobbyUi.HoldTextEntry(_input, _textEntry);
            line.Add(_input);

            Button send = new(Send) { name = "chat-send", tooltip = "Send (Enter)" };
            send.AddToClassList("lobby-chat__send");
            send.Add(LobbyUi.Icon("send"));
            line.Add(send);
            Root.Add(composer);

            SelectChannel(OocChannel.Ooc);
            Rebuild();
        }

        private Button AddChannel(VisualElement parent, OocChannel channel, string label)
        {
            Button button = new(() => SelectChannel(channel))
            {
                name = $"chat-channel-{channel.ToString().ToLowerInvariant()}",
                text = label.ToUpperInvariant(),
            };
            button.AddToClassList("lobby-chat__channel-button");
            button.AddToClassList("lobby-chat__channel-button--" + channel.ToString().ToLowerInvariant());
            button.AddToClassList("lb-titling");
            _channels[channel] = button;
            parent.Add(button);
            return button;
        }

        private void SelectChannel(OocChannel channel)
        {
            _channel = channel;
            foreach ((OocChannel key, Button button) in _channels)
                button.EnableInClassList("lobby-chat__channel-button--active", key == channel);
            foreach (OocChannel each in new OocChannel[] { OocChannel.Ooc, OocChannel.Looc, OocChannel.Admin, OocChannel.Help })
                _composer.EnableInClassList("lobby-chat__composer--" + OocChatFormat.ClassSuffix(each), each == channel);
            if (_input.textEdition != null)
                _input.textEdition.placeholder = channel switch
                {
                    OocChannel.Looc => "Say something to players near your character",
                    OocChannel.Admin => "Message the other admins",
                    OocChannel.Help => "Ask the admins for help",
                    _ => "Say something out of character",
                };
        }

        private void Send()
        {
            string text = _input.value?.Trim() ?? string.Empty;
            if (text.Length == 0) return;
            Debug.Log($"[Lobby] Chat send ({_channel.ToString().ToLowerInvariant()}): {text}");
            Submitted?.Invoke(_channel, text);
            _input.value = string.Empty;
            // A line you send goes to the bottom, so you see it (and what came in while you read further up) arrive.
            JumpToBottom();
            KeepTyping();
        }

        /// <summary>
        /// The field stays ready for the next line, whether Enter or the Send button sent this one: focused again on the
        /// next tick (the button takes focus on its click), unless the chat has gone from view by then.
        /// </summary>
        private void KeepTyping()
        {
            _input.schedule.Execute(() =>
            {
                if (_input.panel == null || !_input.enabledInHierarchy || _input.resolvedStyle.display == DisplayStyle.None)
                {
                    return;
                }

                _input.Focus();
            });
        }

        /// <summary>
        /// Replaces the log snapshot; the log changes only when the version does. Lines added at the end are appended,
        /// and a few at a time (someone speaking) slide in; anything else rebuilds the log in place.
        /// </summary>
        public void SetChat(IEnumerable<OocChatMessage> log, int version, bool admin, bool connected)
        {
            _connected = connected;
            bool rebuild = false;
            if (admin != _admin)
            {
                _admin = admin;
                _adminChannel.style.display = admin ? DisplayStyle.Flex : DisplayStyle.None;
                _helpChannel.style.display = admin ? DisplayStyle.None : DisplayStyle.Flex;
                if (!admin && _channel == OocChannel.Admin) SelectChannel(OocChannel.Ooc);
                if (admin && _channel == OocChannel.Help) SelectChannel(OocChannel.Ooc);
                _version = -1;
                rebuild = true;
            }

            if (version == _version) return;
            _version = version;
            OocChatMessage[] before = _messages;
            _messages = log.ToArray();
            // What is news to the reader (the first snapshot and a change of what the admin sees are not).
            int news = _painted && !rebuild ? CountNewerThan(before) : 0;
            if (!rebuild && _painted && Extends(before, _messages)) Append(before.Length);
            else Rebuild();
            _painted = true;
            _follow.LinesAdded(news);
            RefreshPill();
        }

        /// <summary>
        /// The lines shown that come after the newest line of <paramref name="before"/>, so a log that drops its oldest lines
        /// as it fills still counts what is new. Found by its place, as action lines number apart from the server's; if it
        /// is gone, everything here is new.
        /// </summary>
        private int CountNewerThan(OocChatMessage[] before)
        {
            int newest = before.Length > 0 ? Array.FindLastIndex(_messages, message => message.Id == before[before.Length - 1].Id) : -1;
            int count = 0;
            for (int i = newest + 1; i < _messages.Length; i++)
                if (Shows(_messages[i])) count++;
            return count;
        }

        /// <summary>The new snapshot is the old one with lines added at its end (ids are unique, and lines never swap places).</summary>
        private static bool Extends(OocChatMessage[] before, OocChatMessage[] after)
        {
            if (before.Length == 0) return true;
            return after.Length >= before.Length && after[0].Id == before[0].Id
                && after[before.Length - 1].Id == before[before.Length - 1].Id;
        }

        /// <summary>Adds the lines from <paramref name="from"/> on; a few slide in, a burst just appears.</summary>
        private void Append(int from)
        {
            int added = 0;
            for (int i = from; i < _messages.Length; i++)
                if (Shows(_messages[i])) added++;
            if (added == 0)
            {
                if (_empty != null) _empty.text = EmptyText;
                return;
            }

            _empty?.RemoveFromHierarchy();
            _empty = null;
            bool slide = added <= MaxSlidingLines;
            int index = 0;
            for (int i = from; i < _messages.Length; i++)
            {
                if (!Shows(_messages[i])) continue;
                VisualElement row = Line(_messages[i]);
                _log.Add(row);
                if (slide) UiMotion.Enter(row, index * SlideStepMilliseconds);
                index++;
            }

            if (_follow.Following) RequestPin();
        }

        private void Rebuild()
        {
            _log.Clear();
            _empty = null;
            bool any = false;
            foreach (OocChatMessage message in _messages)
            {
                if (!Shows(message)) continue;
                _log.Add(Line(message));
                any = true;
            }

            if (!any)
            {
                _empty = LobbyUi.Text(EmptyText, "lobby-chat__empty");
                _log.Add(_empty);
            }

            if (_follow.Following) RequestPin();
        }

        private string EmptyText => _connected ? "No messages yet." : "Not connected.";

        private bool Shows(OocChatMessage message) => message.Channel != OocChannel.Admin || _admin;

        /// <summary>The reader scrolled (or a clamp moved the log): at the end follows again and reads, elsewhere stops.</summary>
        private void OnScrolled(float value)
        {
            _follow.Scrolled(value, _log.verticalScroller.highValue);
            RefreshPill();
        }

        /// <summary>
        /// A layout pass finished (a line was added, the panel resized, the tab shown): a following log goes to its new
        /// end. The scroller's range is set by this same pass, so the pin is repeated once the pass has settled.
        /// </summary>
        private void OnLayout()
        {
            if (!_follow.Following) return;
            PinToEnd();
            _log.schedule.Execute(PinIfFollowing).ExecuteLater(1);
        }

        /// <summary>The tab was opened (a switch to it, not a repaint of it): go to the newest line.</summary>
        public void Opened() => JumpToBottom();

        /// <summary>To the newest line: after a line you sent, the pill, or opening the tab.</summary>
        private void JumpToBottom()
        {
            _follow.JumpToBottom();
            RefreshPill();
            RequestPin();
        }

        /// <summary>
        /// Pins now, in case the layout is current, and again on the next tick, after the layout of what was just added
        /// (OnLayout pins on the layout pass itself). Only a following log is pinned.
        /// </summary>
        private void RequestPin()
        {
            PinToEnd();
            _log.schedule.Execute(PinIfFollowing).ExecuteLater(1);
        }

        private void PinIfFollowing()
        {
            if (_follow.Following) PinToEnd();
        }

        private void PinToEnd()
        {
            if (_log.panel == null) return;
            float end = _log.verticalScroller.highValue;
            if (_log.scrollOffset.y < end) _log.scrollOffset = new Vector2(_log.scrollOffset.x, end);
        }

        private void RefreshPill()
        {
            bool show = _follow.Unread > 0;
            _newPill.EnableInClassList("lobby-chat__new--shown", show);
            if (show) _newLabel.text = LobbyChatFollow.PillText(_follow.Unread);
        }

        private static VisualElement Line(OocChatMessage message)
        {
            VisualElement row = LobbyUi.Box("lobby-chat__line");
            // LOOC and admin lines carry their channel's colour as a 2 px edge (Lobby.uss) and a small tag; OOC, the
            // default, is bare.
            row.EnableInClassList("lobby-chat__line--looc", message.Channel == OocChannel.Looc);
            row.EnableInClassList("lobby-chat__line--admin", message.Channel is OocChannel.Admin or OocChannel.Help);
            string time = DateTimeOffset.FromUnixTimeSeconds(message.UnixSeconds).ToLocalTime().ToString("HH:mm");
            row.Add(LobbyUi.Mono(time, "lobby-chat__time"));

            VisualElement body = LobbyUi.Box("lobby-chat__body");
            if (message.IsSystem)
            {
                body.Add(LobbyUi.Text(message.Text, "lobby-chat__system"));
            }
            else
            {
                if (message.Channel != OocChannel.Ooc)
                {
                    Label channel = LobbyUi.Text(OocChatFormat.Tag(message), "lobby-chat__channel");
                    channel.AddToClassList("lobby-chat__channel--" + OocChatFormat.ClassSuffix(message.Channel));
                    if (message.Channel == OocChannel.Radio) CommsFeedView.TintText(channel, CommsFeedView.AsText(message.RadioColour));
                    body.Add(channel);
                }

                // Player-supplied text: never interpret rich-text tags.
                string sender = OocChatFormat.SenderName(message);
                if (sender.Length > 0)
                {
                    Label name = LobbyUi.Text($"{sender}:", "lobby-chat__name");
                    name.EnableInClassList("lobby-chat__name--admin", message.SenderRole >= ServerRoleTypes.Administrator);
                    body.Add(name);
                }

                body.Add(LobbyUi.Text(message.Text, "lobby-chat__text"));
            }

            row.Add(body);
            return row;
        }
    }
}
