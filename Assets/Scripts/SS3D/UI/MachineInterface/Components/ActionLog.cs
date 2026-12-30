using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    [UxmlElement]
    public partial class ActionLog : VisualElement
    {
        private const int DefaultMaxEntries = 4;

        private readonly Label _title;
        private readonly VisualElement _entries;
        private int _maxEntries = DefaultMaxEntries;

        public ActionLog()
        {
            AddToClassList("action-log");

            _title = new Label("ACTION LOG");
            _title.AddToClassList("action-log__title");
            _title.AddToClassList("font-arcade");

            _entries = new VisualElement();
            _entries.AddToClassList("action-log__entries");

            Add(_title);
            Add(_entries);
        }

        [UxmlAttribute]
        public int MaxEntries
        {
            get => _maxEntries;
            set => _maxEntries = value > 0 ? value : DefaultMaxEntries;
        }

        /// <summary>Room for all its lines from the start, empty ones too, so the window around it keeps its size.</summary>
        [UxmlAttribute]
        public bool KeepsRoom { get; set; }

        public void SetEntries(IReadOnlyList<string> entries)
        {
            _entries.Clear();

            int count = Mathf.Min(entries?.Count ?? 0, _maxEntries);
            int lines = KeepsRoom ? _maxEntries : count;
            style.display = lines == 0 ? DisplayStyle.None : DisplayStyle.Flex;

            for (int i = 0; i < lines; i++)
            {
                Label entry = new(i < count ? entries[i] : string.Empty);
                entry.AddToClassList("action-log__entry");
                entry.AddToClassList("font-terminal");
                _entries.Add(entry);
            }
        }
    }
}
