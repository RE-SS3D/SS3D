using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// One page of an app, drawn afresh each time by <see cref="ComputerAppView.Draw"/>: a title, and either lines in a list
    /// that can be pulled (<see cref="AddRow"/>) or anything else, laid out by the app (<see cref="Body"/>).
    /// </summary>
    public sealed class ComputerPage
    {
        private PullList _rows;

        /// <summary>In the window's title bar; the app's name unless changed.</summary>
        public string Title { get; set; }

        public VisualElement Body { get; } = ComputerParts.Box("pda-page");

        internal PullList Rows => _rows;

        public void AddRow(VisualElement row)
        {
            if (_rows == null)
            {
                _rows = new PullList("pda-rows");
                Body.Insert(0, _rows);
            }

            _rows.Add(row);
        }
    }
}
