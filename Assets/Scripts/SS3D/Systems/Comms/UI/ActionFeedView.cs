using System.Collections.Generic;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms.UI
{
    /// <summary>
    /// The action feed: what <see cref="ActionFeedModel"/> holds, as rows down from the top centre of the screen
    /// (action-messages.md §5). The newest is on top, so an old one leaves from the bottom and moves nothing. It makes room
    /// for the station's banner (<see cref="MoveDown"/>). Part of <see cref="CommsFeedView"/>, styled in CommsFeed.uss.
    /// </summary>
    internal sealed class ActionFeedView
    {
        private readonly Dictionary<ActionFeedModel.Line, Row> _rows = new();
        private readonly List<ActionFeedModel.Line> _gone = new();
        private float _down;

        public ActionFeedView()
        {
            Root = new VisualElement { name = "action-feed", pickingMode = PickingMode.Ignore };
            Root.AddToClassList("action-feed");
        }

        public VisualElement Root { get; }

        public void Render(IReadOnlyList<ActionFeedModel.Line> lines, float now)
        {
            RemoveGone(lines);
            for (int i = 0; i < lines.Count; i++)
            {
                ActionFeedModel.Line line = lines[i];
                bool isNew = !_rows.TryGetValue(line, out Row row);
                if (isNew)
                {
                    row = new Row(line);
                    _rows[line] = row;
                }

                if (i >= Root.childCount || Root[i] != row.Root)
                {
                    row.Root.RemoveFromHierarchy();
                    Root.Insert(i, row.Root);
                }

                if (isNew)
                {
                    UiMotion.Enter(row.Root);
                }

                row.Refresh(line, now);
            }
        }

        /// <summary>Eases the feed down by <paramref name="pixels"/> to clear the banner, or back up at 0.</summary>
        public void MoveDown(float pixels)
        {
            if (Mathf.Approximately(pixels, _down))
            {
                return;
            }

            _down = pixels;
            Root.style.translate = new Translate(0f, pixels);
        }

        private void RemoveGone(IReadOnlyList<ActionFeedModel.Line> lines)
        {
            _gone.Clear();
            foreach (ActionFeedModel.Line shown in _rows.Keys)
            {
                bool still = false;
                for (int i = 0; i < lines.Count && !still; i++)
                {
                    still = lines[i] == shown;
                }

                if (!still)
                {
                    _gone.Add(shown);
                }
            }

            foreach (ActionFeedModel.Line line in _gone)
            {
                _rows[line].Root.RemoveFromHierarchy();
                _rows.Remove(line);
            }
        }

        private sealed class Row
        {
            private readonly Label _count;
            private int _shownCount = 1;

            public Row(ActionFeedModel.Line line)
            {
                Root = new VisualElement { pickingMode = PickingMode.Ignore };
                Root.AddToClassList("action-line");
                Root.AddToClassList(line.Kind switch
                {
                    ActionFeedKind.AimedAtYou => "action-line--aimed",
                    ActionFeedKind.Hostile => "action-line--hostile",
                    ActionFeedKind.Refusal => "action-line--refusal",
                    _ => "action-line--routine",
                });
                Root.EnableInClassList("action-line--gesture", line.Gesture);

                VisualElement icon = new() { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("action-line__icon");
                Root.Add(icon);

                // Rich text for the names' colours: every name and word in an action line had its angle brackets taken out
                // (ActionNameColours). A refusal is plain text.
                Label text = new(line.Text) { enableRichText = line.Kind != ActionFeedKind.Refusal, pickingMode = PickingMode.Ignore };
                text.AddToClassList("action-line__text");
                Root.Add(text);

                _count = new Label { enableRichText = false, pickingMode = PickingMode.Ignore };
                _count.AddToClassList("action-line__count");
                _count.style.display = DisplayStyle.None;
                Root.Add(_count);
            }

            public VisualElement Root { get; }

            public void Refresh(ActionFeedModel.Line line, float now)
            {
                if (line.Count != _shownCount)
                {
                    _shownCount = line.Count;
                    _count.text = "×" + line.Count;
                    _count.style.display = DisplayStyle.Flex;
                }

                // The entrance's classes own the opacity until the line starts to go.
                float opacity = line.Opacity(now);
                Root.style.opacity = opacity < 1f ? opacity : StyleKeyword.Null;
            }
        }
    }
}
