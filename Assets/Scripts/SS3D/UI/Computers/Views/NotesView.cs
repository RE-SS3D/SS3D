using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Systems.Computers.Apps;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// The notes, by their first line, and the page one is written on. Save only shows once something changed; it saves and
    /// goes back to the list. Back leaves without saving.
    /// </summary>
    public sealed partial class NotesView : ComputerAppView
    {
        private const int List = -1;

        private List<(int Id, string Text)> _notes = new();

        /// <summary>The id of the note on the page.</summary>
        private int _editing = List;
        private string _draft = string.Empty;
        private ComputerTap _save;

        public override string Id => NotesApp.AppId;

        protected override bool KeepsPage => _editing != List;

        private bool IsNew => _notes.All(note => note.Id != _editing);

        private string Saved => _notes.Find(note => note.Id == _editing).Text ?? string.Empty;

        public override bool Back()
        {
            if (_editing == List)
            {
                return false;
            }

            Turn(List);
            return true;
        }

        protected override void Read(BinaryReader data)
        {
            _notes = NotesApp.Read(data);
            if (OnComputer)
            {
                MergeDrafts();
            }
        }

        protected override void Refresh()
        {
            // A computer's editor stays as it is, half written notes and all; only its Save goes once everything is saved.
            if (_open != null && _paper?.panel != null)
            {
                if (_paper.value != _open.Text)
                {
                    _paper.SetValueWithoutNotify(_open.Text);
                }

                ShowWritten();
            }
            else
            {
                Redraw();
            }
        }

        protected override void Draw(ComputerPage page)
        {
            if (OnComputer)
            {
                DrawEditor(page);
                return;
            }

            if (_editing != List)
            {
                DrawNote(page);
                return;
            }

            if (_notes.Count < NotesApp.MaxNotes)
            {
                page.AddRow(ComputerParts.Row("pencil", "New note", null, () => Turn(NotesApp.NewNote)));
            }

            foreach ((int id, string text) in _notes)
            {
                page.AddRow(ComputerParts.Row("document", FirstLine(text), null, () => Turn(id)));
            }
        }

        internal static string FirstLine(string note)
        {
            string text = note.Trim();
            int end = text.IndexOf('\n');
            return end < 0 ? text : text[..end].TrimEnd();
        }

        private void DrawNote(ComputerPage page)
        {
            page.Title = IsNew ? "New note" : FirstLine(Saved);
            page.Body.AddToClassList("pda-page--padded");

            page.Body.Add(Paper(ComputerParts.Field(_draft, NotesApp.NoteLength, true, Changed)));

            VisualElement end = ComputerParts.Box("pda-ends");
            if (!IsNew)
            {
                end.Add(ComputerParts.AskingPush("Delete", Again("delete"), () => Finish(NotesApp.Delete)));
            }

            _save = ComputerParts.Push("Save", () => Finish(NotesApp.Save));
            _save.AddToClassList("pda-push--last");
            end.Add(_save);
            page.Body.Add(end);
            Changed(_draft);
        }

        /// <summary>A sheet that follows what is typed on it.</summary>
        private static PullList Paper(TextField field)
        {
            PullList paper = new("pda-paper");
            paper.Add(field);
            field.RegisterCallback<KeyDownEvent>(_ => field.schedule.Execute(() =>
            {
                float line = field.textSelection.cursorPosition.y;
                paper.Reveal(line - field.resolvedStyle.fontSize, line + field.resolvedStyle.fontSize);
            }), TrickleDown.TrickleDown);
            return paper;
        }

        private void Changed(string text)
        {
            _draft = text;
            _save.EnableInClassList("is-gone", _draft == Saved || (IsNew && string.IsNullOrWhiteSpace(_draft)));
        }

        private void Finish(byte action)
        {
            Send(action, _editing, action == NotesApp.Save ? _draft : string.Empty);
            Turn(List);
        }

        private void Turn(int note)
        {
            _editing = note;
            _draft = note == List ? string.Empty : Saved;
            TurnPage();
        }
    }
}
