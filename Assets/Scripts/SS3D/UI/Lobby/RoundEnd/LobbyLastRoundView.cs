using System;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Rounds;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// The lobby's Last Round tab (effort <c>2026-11_round-end-loop</c> Decision 6): the last outcome, kept until the
    /// next round ends, so lobby players and latecomers can read it. Drawn as the UI bible's lobby, "last round".
    /// </summary>
    public sealed class LobbyLastRoundView
    {
        private RoundSummaryModel _model;
        private StyleSheet _style;
        private Func<string, Department> _departmentOf;

        public VisualElement Root { get; }

        public RoundSummaryModel Model => _model;

        public LobbyLastRoundView()
        {
            Root = new VisualElement { name = "last-round" };
            Root.AddToClassList(RoundSummaryView.RootClass);
            Root.AddToClassList("round-end--tab");
            Rebuild();
        }

        /// <summary>
        /// Shows <paramref name="model"/>; another one rebuilds the tab. <paramref name="departmentOf"/> gives a job's
        /// department, for the crew rows' colours.
        /// </summary>
        public void Set(RoundSummaryModel model, StyleSheet style, Func<string, Department> departmentOf)
        {
            if (style != null && style != _style)
            {
                if (_style != null) Root.styleSheets.Remove(_style);
                _style = style;
                Root.styleSheets.Add(style);
            }

            if (ReferenceEquals(model, _model)) return;
            _model = model;
            _departmentOf = departmentOf;
            Rebuild();
        }

        private void Rebuild()
        {
            Root.Clear();
            RoundSummaryView.ApplyWinner(Root, _model?.Outcome.Winner ?? RoundWinner.None);
            if (_model == null)
            {
                VisualElement empty = RoundSummaryView.Box("round-end__tab-empty");
                empty.Add(RoundSummaryView.Text("No round has ended on this server yet.", "round-end__tab-note"));
                Root.Add(empty);
                return;
            }

            RoundOutcome outcome = _model.Outcome;
            VisualElement header = RoundSummaryView.Box("round-end__header");
            header.Add(RoundSummaryView.Caps("Last round", "round-end__eyebrow"));
            header.Add(RoundSummaryView.Text($"Round {outcome.RoundId} · {RoundOutcomeText.Duration(outcome.DurationSeconds)}", "round-end__header-time"));
            header.Add(RoundSummaryView.Box("round-end__spacer"));
            header.Add(RoundSummaryView.Text("Kept until the next round ends.", "round-end__tab-note"));
            Root.Add(header);

            RoundSummaryView.BuildBody(Root, _model, RoundSummaryView.Look.Tab, _departmentOf);
        }
    }
}
