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
        private readonly VisualElement _card;
        private readonly Label _about;
        private readonly Label _voice;
        private string _service = string.Empty;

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
            _card = LobbyUi.Box("lobby-prompt__card");
            _card.focusable = true;

            VisualElement head = LobbyUi.Box("lobby-notice__head");
            head.Add(LobbyUi.Icon("warning"));
            head.Add(LobbyUi.Titling("This station’s AI is not human", "lobby-prompt__title"));
            _card.Add(head);
            _about = LobbyUi.Text("", "lobby-prompt__text");
            _about.name = "ai-notice-about";
            _card.Add(_about);

            _card.Add(Choice("ai-notice-heard", "Let it hear me", "You can talk with it and ask it for help.",
                "Sent: what you say on the crew’s radio, and out loud while you talk with it.", () => Answer(true)));
            _card.Add(Choice("ai-notice-unheard", "Keep my words private", "You play without its help: it can’t hear or answer you.",
                "Nothing you say or write is sent. It still sees you, and can still act against you.", () => Answer(false)));

            Fact("Sent either way", "Your character’s name and job, and what cameras see: where they are and what they hold.");
            Fact("Never sent", "Your account name, IP address, OOC, LOOC, dead chat, admin help, other talk in a room, and sound from your microphone.");
            Fact("Change your mind", "In the settings, under Audio.");
            _voice = LobbyUi.Text("", "lobby-notice__fact");
            _voice.name = "ai-notice-voice";
            _card.Add(_voice);

            Button leave = new(() => Declined?.Invoke()) { name = "ai-notice-leave", text = "Leave server" };
            leave.AddToClassList("lobby-notice__leave");
            _card.Add(leave);
            Root.Add(_card);
        }

        /// <summary>Asks about <paramref name="service"/>; empty hides it.</summary>
        /// <param name="voiceMegabytes">What the AI's voice will download once they answer; 0 when nothing will.</param>
        public void Set(string service, int voiceMegabytes = 0)
        {
            _voice.text = $"Its voice downloads once ({voiceMegabytes} MB). You can turn it off in the settings, under Audio.";
            _voice.style.display = voiceMegabytes > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            service ??= string.Empty;
            if (service == _service) return;
            _service = service;
            Root.style.display = IsOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (!IsOpen) return;

            _about.text = $"A large language model (LLM) plays it, on {service}. Choose whether it gets what you say.";
            // Neither answer has the focus: a stray Enter mustn't give one.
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

        /// <summary>What the two choices do.</summary>
        public void Answer(bool allows)
        {
            if (!IsOpen) return;
            string service = _service;
            Set(string.Empty);
            Answered?.Invoke(service, allows);
        }

        private void Fact(string heading, string text)
        {
            Label fact = LobbyUi.Text("", "lobby-notice__fact");
            fact.enableRichText = true;
            fact.text = $"<b>{heading}:</b> {text}";
            _card.Add(fact);
        }

        private static Button Choice(string name, string title, string meaning, string sent, Action clicked)
        {
            Button choice = new(clicked) { name = name };
            choice.AddToClassList("lobby-notice__choice");
            choice.Add(LobbyUi.Titling(title, "lobby-notice__choice-title"));
            choice.Add(LobbyUi.Text(meaning, "lobby-notice__choice-text"));
            choice.Add(LobbyUi.Text(sent, "lobby-notice__choice-text"));
            foreach (VisualElement line in choice.Children()) line.pickingMode = PickingMode.Ignore;
            return choice;
        }
    }
}
