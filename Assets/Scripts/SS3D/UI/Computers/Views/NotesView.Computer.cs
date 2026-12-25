using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Computers.Apps;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// On a computer, a text editor: the notes are in its File menu, and Save, there and on the menu bar once something
    /// changed, keeps every note written and leaves the editor open. Closing it saves nothing. Whoever
    /// watches sees what was saved.
    /// </summary>
    public sealed partial class NotesView
    {
        private const long PlaceMs = 150;

        private readonly List<Draft> _drafts = new();
        private Draft _open;
        private TextField _paper;

        private bool HasChanges => _drafts.Any(draft => draft.IsChanged);

        private void DrawEditor(ComputerPage page)
        {
            if (_drafts.Count == 0)
            {
                _drafts.Add(new Draft());
            }

            _open ??= _drafts[0];
            page.Title = TitleOf(_open.Text);

            VisualElement body = ComputerProgramParts.Program(page);
            body.AddToClassList("pda-program--menus");
            ComputerMenu file = null;
            file = new ComputerMenu("File", () => FileMenu(file));
            _save = ComputerParts.Push("Save", SaveAll);
            _save.AddToClassList("pda-push--last");
            VisualElement menus = ComputerParts.Box("pda-menus");
            menus.Add(file);
            menus.Add(_save);

            _paper = ComputerParts.Field(_open.Text, NotesApp.NoteLength, true, Write);
            Label place = ComputerParts.Text(string.Empty);
            _paper.schedule.Execute(() => place.text = PlaceIn(_paper)).Every(PlaceMs);
            body.Add(ComputerProgramParts.Status(place));
            body.Add(Paper(_paper));
            body.Add(menus);
            ShowWritten();
        }

        private IEnumerable<VisualElement> FileMenu(ComputerMenu menu)
        {
            ComputerTap add = menu.Line("New", () => ReadNote(new Draft()));
            add.SetEnabled(_drafts.Count < NotesApp.MaxNotes);
            yield return add;
            ComputerTap save = menu.Line("Save", SaveAll);
            save.SetEnabled(HasChanges);
            yield return save;
            yield return ComputerMenu.Rule();
            foreach (Draft draft in _drafts)
            {
                yield return menu.Line(NameOf(draft.Text), () => ReadNote(draft), draft == _open);
            }

            yield return ComputerMenu.Rule();
            yield return menu.AskingLine("Delete", Again("delete"), DeleteOpen);
            yield return menu.Line("Close", Close);
        }

        private static string NameOf(string note) => string.IsNullOrWhiteSpace(note) ? "New note" : FirstLine(note);

        private static string TitleOf(string note) => NameOf(note) + " - Notes";

        private static string PlaceIn(TextField paper)
        {
            string before = paper.value[..Mathf.Clamp(paper.cursorIndex, 0, paper.value.Length)];
            return $"Line {before.Count(letter => letter == '\n') + 1}, column {before.Length - before.LastIndexOf('\n')}";
        }

        private void Write(string text)
        {
            _open.Text = text;
            ShowWritten();
        }

        private void ShowWritten()
        {
            ShowTitle(TitleOf(_open.Text));
            _save.EnableInClassList("is-gone", !HasChanges);
        }

        private void ReadNote(Draft note)
        {
            if (!_drafts.Contains(note))
            {
                _drafts.Add(note);
            }

            _open = note;
            TurnPage();
        }

        private void SaveAll()
        {
            foreach (Draft draft in _drafts.Where(draft => draft.IsChanged))
            {
                Send(NotesApp.Save, draft.Id, draft.Text);
                if (draft.Id == NotesApp.NewNote)
                {
                    // The device names it when it answers. Until then it counts as saved, so a second click doesn't save it twice.
                    draft.Saved = draft.Text;
                }
            }

            _drafts.RemoveAll(draft => string.IsNullOrWhiteSpace(draft.Text));
            if (_drafts.Contains(_open))
            {
                ShowWritten();
            }
            else
            {
                _open = null;
                TurnPage();
            }
        }

        private void DeleteOpen()
        {
            if (_open.Id != NotesApp.NewNote)
            {
                Send(NotesApp.Delete, _open.Id);
            }

            int at = _drafts.IndexOf(_open);
            _drafts.Remove(_open);
            _open = _drafts.ElementAtOrDefault(Mathf.Max(0, at - 1));
            TurnPage();
        }

        /// <summary>Takes in what the device has now, and keeps what was written here since.</summary>
        private void MergeDrafts()
        {
            _drafts.RemoveAll(draft => draft.Id != NotesApp.NewNote && _notes.All(note => note.Id != draft.Id));
            foreach ((int id, string text) in _notes)
            {
                Draft draft = _drafts.Find(one => one.Id == id) ?? _drafts.Find(one => one.Id == NotesApp.NewNote && one.Saved == text);
                if (draft == null)
                {
                    draft = new Draft();
                    _drafts.Add(draft);
                }

                draft.Text = draft.IsChanged ? draft.Text : text;
                draft.Saved = text;
                draft.Id = id;
            }

            if (!_drafts.Contains(_open))
            {
                _open = null;
            }
        }

        /// <summary>A note as it is written here.</summary>
        private sealed class Draft
        {
            /// <summary>The device's number for it.</summary>
            public int Id { get; set; } = NotesApp.NewNote;

            public string Saved { get; set; } = string.Empty;

            public string Text { get; set; } = string.Empty;

            public bool IsChanged => Text != Saved && (Id != NotesApp.NewNote || !string.IsNullOrWhiteSpace(Text));
        }
    }
}
