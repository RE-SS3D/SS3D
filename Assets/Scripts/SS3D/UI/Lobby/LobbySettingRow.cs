using System;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>What a row's note says about its setting; Neutral just explains it.</summary>
    internal enum LobbyNoteTone
    {
        Neutral = 0,
        Ok = 1,
        Warning = 2,
        Danger = 3,
    }

    /// <summary>
    /// One Server Settings row in the player Settings' look (PlayerSettingsPanel.uss): the name and a note on the left, the
    /// control on the right.
    /// </summary>
    internal sealed class LobbySettingRow
    {
        private readonly Label _note;

        public LobbySettingRow(VisualElement group, string label, string note = null)
        {
            Root = LobbyUi.Box("settings-panel__row");
            VisualElement copy = LobbyUi.Box("settings-panel__row-copy");
            copy.Add(LobbyUi.Text(label, "settings-panel__row-label"));
            NoteBox = LobbyUi.Box("settings-panel__note");
            _note = LobbyUi.Text(string.Empty, "settings-panel__note-text");
            NoteBox.Add(_note);
            copy.Add(NoteBox);
            Root.Add(copy);
            Control = LobbyUi.Box("settings-panel__control");
            Root.Add(Control);
            group.Add(Root);
            SetNote(note);
        }

        public VisualElement Root { get; }

        public VisualElement Control { get; }

        public Label NoteText => _note;

        private VisualElement NoteBox { get; }

        /// <summary>A titled group of rows. Its title label is <paramref name="heading"/>.</summary>
        public static VisualElement Group(VisualElement parent, string title, out Label heading)
        {
            VisualElement group = LobbyUi.Box("settings-panel__group");
            heading = LobbyUi.Text(title.ToUpperInvariant(), "settings-panel__group-title");
            group.Add(heading);
            parent.Add(group);
            return group;
        }

        public static VisualElement Group(VisualElement parent, string title) => Group(parent, title, out _);

        /// <summary>Shows or takes away <paramref name="element"/>: a setting that does nothing right now isn't shown.</summary>
        public static void Show(VisualElement element, bool shown) => element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;

        public void SetNote(string text, LobbyNoteTone tone = LobbyNoteTone.Neutral)
        {
            Show(NoteBox, !string.IsNullOrEmpty(text));
            _note.text = text ?? string.Empty;
            _note.EnableInClassList("lobby-admin__note--ok", tone == LobbyNoteTone.Ok);
            _note.EnableInClassList("lobby-admin__note--warn", tone == LobbyNoteTone.Warning);
            _note.EnableInClassList("lobby-admin__note--danger", tone == LobbyNoteTone.Danger);
        }

        /// <summary>A row with one button per choice.</summary>
        public LobbySegments AddSegments(string name, string[] choices, Action<string> picked)
        {
            LobbySegments segments = new(choices) { name = name };
            segments.Picked += picked;
            Control.Add(segments);
            return segments;
        }
    }
}
