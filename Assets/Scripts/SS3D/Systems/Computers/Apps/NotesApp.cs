using System.Collections.Generic;
using System.IO;

namespace SS3D.Systems.Computers.Apps
{
    /// <summary>Plain text someone writes for themselves (/tg/ <c>notepad.dm</c>). It is on the device, for whoever has it.</summary>
    public sealed class NotesApp : ComputerApp
    {
        public const string AppId = "notes";

        /// <summary>
        /// Saves the text over the note whose id is <see cref="ComputerInput.Value"/>, or as a new one when there is none. Empty
        /// deletes it.
        /// </summary>
        public const byte Save = 1;
        public const byte Delete = 2;

        /// <summary>The id of a note that isn't on the device yet.</summary>
        public const int NewNote = 0;

        public const int MaxNotes = 24;
        public const int NoteLength = 1000;

        private readonly List<(int Id, string Text)> _notes = new();
        private int _lastId = NewNote;

        public override string Id => AppId;

        public override bool IsTheCards => false;

        public override int MaxTextLength => NoteLength;

        /// <summary>The ids stay when another note is deleted.</summary>
        public IReadOnlyList<(int Id, string Text)> Notes => _notes;

        public static List<(int Id, string Text)> Read(BinaryReader data)
        {
            List<(int, string)> notes = new();
            for (int left = data.ReadByte(); left > 0; left--)
            {
                notes.Add((data.ReadInt32(), data.ReadString()));
            }

            return notes;
        }

        public override void Write(BinaryWriter data)
        {
            data.Write((byte)_notes.Count);
            foreach ((int id, string text) in _notes)
            {
                data.Write(id);
                data.Write(text);
            }
        }

        public override void Input(in ComputerInput input)
        {
            int id = input.Value;
            int at = _notes.FindIndex(note => note.Id == id);
            bool empty = string.IsNullOrWhiteSpace(input.Text);
            if (input.Action == Save && !empty && at >= 0)
            {
                _notes[at] = (id, input.Text);
            }
            else if (input.Action == Save && !empty && _notes.Count < MaxNotes)
            {
                _notes.Add((++_lastId, input.Text));
            }
            else if (at >= 0 && (input.Action == Delete || (input.Action == Save && empty)))
            {
                _notes.RemoveAt(at);
            }

            Changed();
        }
    }
}
