using System;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// Tells a player that a language model plays the station AI, and asks whether it may have what they say, before they
    /// play (ai-cyborgs.md §9). Either answer lets them play. It covers the whole lobby until they answer or leave; the host
    /// remembers the answer.
    /// </summary>
    public sealed class LobbyAiNotice
    {
        private const string Picked = "lobby-notice__choice--picked";

        private readonly VisualElement _card;
        private readonly Label _about;
        private readonly Label _later;
        private readonly Button _heard;
        private readonly Button _unheard;
        private readonly VisualElement _hint;
        private readonly VisualElement _sent;
        private readonly VisualElement _never;
        private readonly Button _confirm;
        private string _service = string.Empty;
        private bool? _allows;

        /// <summary>The service, and whether what they say may be sent to it.</summary>
        public event Action<string, bool> Answered;

        public event Action Declined;

        public VisualElement Root { get; }

        public bool IsOpen => _service.Length > 0;

        public LobbyAiNotice()
        {
            Root = LobbyUi.Box("lobby-prompt");
            Root.name = "ai-notice";
            Root.style.display = DisplayStyle.None;
            _card = LobbyUi.Box("lobby-prompt__card", "lobby-notice__card");
            _card.focusable = true;

            VisualElement head = LobbyUi.Box("lobby-notice__head");
            head.Add(LobbyUi.Icon("warning"));
            head.Add(LobbyUi.Titling("This station’s AI is not human", "lobby-prompt__title"));
            _card.Add(head);
            _about = LobbyUi.Text("", "lobby-prompt__text");
            _about.name = "ai-notice-about";
            _card.Add(_about);

            VisualElement choices = LobbyUi.Box("lobby-notice__choices");
            _heard = Choice("ai-notice-heard", "speakerphone", "Talk with it", "Ask for help, or just argue.", () => Choose(true));
            // Not "hear": that reads as if the microphone were sent.
            _heard.Q(className: "lobby-notice__choice-head").Add(LobbyUi.Text("(Recommended)", "lobby-notice__recommended"));
            _unheard = Choice("ai-notice-unheard", "lock", "Keep my words private",
                "It can’t answer or help you. It still sees you, and can act against you.", () => Choose(false));
            choices.Add(_heard);
            choices.Add(_unheard);
            _card.Add(choices);

            // As tall with either answer as with none, so nothing moves under the mouse.
            VisualElement details = LobbyUi.Box("lobby-notice__details");
            _hint = LobbyUi.Text("Pick one to see what is sent.", "lobby-notice__hint");
            _sent = LobbyUi.Box("lobby-prompt__list");
            _sent.name = "ai-notice-sent";
            _never = LobbyUi.Box("lobby-prompt__list");
            _never.name = "ai-notice-never";
            details.Add(_hint);
            details.Add(_sent);
            details.Add(_never);
            _card.Add(details);

            _later = LobbyUi.Text("", "lobby-prompt__text");
            _later.name = "ai-notice-later";
            _card.Add(_later);

            VisualElement buttons = LobbyUi.Box("lobby-prompt__buttons", "lobby-notice__buttons");
            Button leave = new(() => Declined?.Invoke()) { name = "ai-notice-leave", text = "Leave server" };
            leave.AddToClassList("lobby-notice__leave");
            buttons.Add(leave);
            _confirm = new Button(Confirm) { name = "ai-notice-confirm", text = "CONTINUE" };
            _confirm.AddToClassList("lobby-admin__button");
            _confirm.AddToClassList("lobby-admin__button--start");
            _confirm.AddToClassList("lb-titling");
            buttons.Add(_confirm);
            _card.Add(buttons);
            Root.Add(_card);
        }

        /// <summary>Asks about <paramref name="service"/>; empty hides it.</summary>
        /// <param name="voiceMegabytes">What the AI's voice will download once they answer; 0 when nothing will.</param>
        public void Set(string service, int voiceMegabytes = 0)
        {
            _later.text = voiceMegabytes > 0
                ? $"Its voice downloads once ({voiceMegabytes} MB). You can change both in the settings."
                : "You can change this in the settings.";
            service ??= string.Empty;
            if (service == _service) return;
            _service = service;
            Root.style.display = IsOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (!IsOpen) return;

            _about.text = $"A large language model (LLM) plays it, on {service}.";
            // Nothing is picked for them, and no answer has the focus: a stray Enter mustn't give one.
            Show(null);
            _card.Focus();
            UiMotion.Enter(Root);
            _card.AddToClassList("ui-enter--scale");
            UiMotion.Enter(_card, 30);
        }

        /// <summary>Forgets the open question (the shell detached).</summary>
        public void Reset()
        {
            _service = string.Empty;
            Answered = null;
            Declined = null;
        }

        /// <summary>Picks an answer and shows what it means; <see cref="Confirm"/> gives it.</summary>
        public void Choose(bool allows) => Show(allows);

        /// <summary>What "Continue" does.</summary>
        public void Confirm()
        {
            if (!IsOpen || _allows is not { } allows) return;
            string service = _service;
            Set(string.Empty);
            Answered?.Invoke(service, allows);
        }

        private void Show(bool? allows)
        {
            _allows = allows;
            _heard.EnableInClassList(Picked, allows == true);
            _unheard.EnableInClassList(Picked, allows == false);
            _confirm.SetEnabled(allows != null);
            _hint.style.display = allows == null ? DisplayStyle.Flex : DisplayStyle.None;
            _sent.style.display = allows == null ? DisplayStyle.None : DisplayStyle.Flex;
            _never.style.display = _sent.style.display;
            if (allows == null) return;

            const string who = "Your character’s name and job";
            const string seen = "What cameras see: where your character is and what they hold";
            const string account = "Your account name and IP address";
            const string chats = "OOC, LOOC, dead chat and admin help";
            const string microphone = "Sound from your microphone";
            string sentTitle = $"Sent as text to {_service}";
            if (allows == true)
            {
                Fill(_sent, sentTitle, "What you say on the crew’s radio or announce to the station",
                    "What you say to the AI, and in the 20 seconds after it answers", who, seen);
                Fill(_never, "Never sent", "Anything else you say in a room", account, chats, microphone);
            }
            else
            {
                Fill(_sent, sentTitle, who, seen);
                Fill(_never, "Never sent", "Anything you say or write, on the radio or in a room", account, chats, microphone);
            }
        }

        private static void Fill(VisualElement box, string heading, params string[] lines)
        {
            box.Clear();
            box.Add(LobbyUi.Titling(heading, "lobby-prompt__list-title"));
            foreach (string line in lines) box.Add(LobbyUi.Text("•  " + line, "lobby-prompt__list-line"));
        }

        private static Button Choice(string name, string icon, string title, string meaning, Action clicked)
        {
            Button choice = new(clicked) { name = name };
            choice.AddToClassList("lobby-notice__choice");
            VisualElement head = LobbyUi.Box("lobby-notice__choice-head");
            head.Add(LobbyUi.Icon(icon));
            head.Add(LobbyUi.Titling(title, "lobby-notice__choice-title"));
            choice.Add(head);
            choice.Add(LobbyUi.Text(meaning, "lobby-notice__choice-text"));
            choice.Query().ForEach(part => part.pickingMode = part == choice ? PickingMode.Position : PickingMode.Ignore);
            return choice;
        }
    }
}
