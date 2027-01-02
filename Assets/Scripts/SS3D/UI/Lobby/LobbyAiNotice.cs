using System;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// Tells a player that a language model plays the station AI, and where their chat goes, before they play
    /// (ai-cyborgs.md §9). It covers the whole lobby until they agree or leave; the host remembers that they agreed.
    /// </summary>
    public sealed class LobbyAiNotice
    {
        private readonly VisualElement _card;
        private readonly Label _sent;
        private readonly Label _voice;
        private string _service = string.Empty;

        /// <summary>The service they agreed to.</summary>
        public event Action<string> Accepted;

        public event Action Declined;

        public VisualElement Root { get; }

        public bool IsOpen => _service.Length > 0;

        public LobbyAiNotice()
        {
            Root = LobbyUi.Box("lobby-prompt");
            Root.name = "ai-notice";
            Root.style.display = DisplayStyle.None;
            _card = LobbyUi.Box("lobby-prompt__card");
            _card.Add(LobbyUi.Titling("This server uses an LLM", "lobby-prompt__title"));
            _card.Add(LobbyUi.Text("A large language model (LLM) plays the station AI, on an outside service.", "lobby-prompt__text"));
            _sent = List("ai-notice-sent", "", "What you say on the crew’s radio", "What you say out loud to the station AI,\n    and for 20 seconds after it answers you",
                "Your character’s name and job", "Where cameras see your character");
            List("ai-notice-never", "Never sent", "Your account name and IP address", "OOC, LOOC, dead chat and admin help",
                "Anything else you say in a room", "Sound from your microphone");

            _voice = LobbyUi.Text("", "lobby-prompt__text");
            _voice.name = "ai-notice-voice";
            _card.Add(_voice);

            VisualElement buttons = LobbyUi.Box("lobby-prompt__buttons");
            buttons.Add(Button("ai-notice-leave", "Leave server", () => Declined?.Invoke()));
            Button accept = Button("ai-notice-accept", "I understand", Accept);
            accept.AddToClassList("lobby-admin__button--start");
            buttons.Add(accept);
            _card.Add(buttons);
            Root.Add(_card);
        }

        /// <summary>Asks about <paramref name="service"/>; empty hides it.</summary>
        /// <param name="voiceMegabytes">What the AI's voice will download once they agree; 0 when nothing will.</param>
        public void Set(string service, int voiceMegabytes = 0)
        {
            _voice.text = $"Its voice downloads once ({voiceMegabytes} MB). You can turn it off in the settings, under Audio.";
            _voice.style.display = voiceMegabytes > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            service ??= string.Empty;
            if (service == _service) return;
            _service = service;
            Root.style.display = IsOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (!IsOpen) return;

            _sent.text = $"Sent to {service}".ToUpperInvariant();
            Root.Q<Button>("ai-notice-accept").Focus();
            UiMotion.Enter(Root);
            _card.AddToClassList("ui-enter--scale");
            UiMotion.Enter(_card, 30);
        }

        /// <summary>Forgets the open question (the shell detached).</summary>
        public void Reset()
        {
            _service = string.Empty;
            Accepted = null;
            Declined = null;
        }

        /// <summary>What "I understand" does.</summary>
        public void Accept()
        {
            if (!IsOpen) return;
            string service = _service;
            Set(string.Empty);
            Accepted?.Invoke(service);
        }

        /// <summary>A headed list; returns its heading.</summary>
        private Label List(string name, string heading, params string[] lines)
        {
            VisualElement box = LobbyUi.Box("lobby-prompt__list");
            box.name = name;
            Label title = LobbyUi.Titling(heading, "lobby-prompt__list-title");
            box.Add(title);
            foreach (string line in lines) box.Add(LobbyUi.Text("•  " + line, "lobby-prompt__list-line"));
            _card.Add(box);
            return title;
        }

        private static Button Button(string name, string label, Action clicked)
        {
            Button button = new(clicked) { name = name, text = label.ToUpperInvariant() };
            button.AddToClassList("lobby-admin__button");
            button.AddToClassList("lb-titling");
            return button;
        }
    }
}
