using System;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Rounds;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// Builds the round-end ledger (<c>round-end.md</c> §5) from a <see cref="RoundSummaryModel"/>: result,
    /// gamemode and the viewer's fate, the antagonist roster with objectives, and everyone else. Shared by
    /// the in-round overlay (<see cref="RoundEndOverlay"/>) and the lobby's Last Round tab, each as the UI bible
    /// draws it (<see cref="Look"/>). Styles: <c>RoundEnd.uss</c>.
    /// </summary>
    public static class RoundSummaryView
    {
        /// <summary>The bible's two drawings of the same ledger.</summary>
        public enum Look
        {
            /// <summary><c>#gameplay/round-end</c>: read in seconds over a live round, so icons stand for words.</summary>
            Overlay = 0,
            /// <summary><c>#lobby</c>, "last round": read at leisure, in words and department colours.</summary>
            Tab = 1,
        }

        public const string RootClass = "round-end";

        /// <summary>The winner tint class for <paramref name="winner"/>, set on the summary's root.</summary>
        public static string WinnerClass(RoundWinner winner) => winner switch
        {
            RoundWinner.Operatives or RoundWinner.OperativesMinor => "round-end--ops",
            RoundWinner.Crew => "round-end--crew",
            _ => "round-end--none",
        };

        public static void ApplyWinner(VisualElement root, RoundWinner winner)
        {
            foreach (RoundWinner each in new RoundWinner[] { RoundWinner.None, RoundWinner.Operatives, RoundWinner.Crew })
                root.RemoveFromClassList(WinnerClass(each));
            root.AddToClassList(WinnerClass(winner));
        }

        /// <summary>
        /// Result, facts, antagonists and the crew roster; the roster scrolls once the space runs out.
        /// <paramref name="departmentOf"/> colours the tab's crew rows; without it they stay neutral.
        /// </summary>
        public static void BuildBody(VisualElement parent, RoundSummaryModel model, Look look, Func<string, Department> departmentOf = null)
        {
            parent.Add(BuildResult(model, look));
            parent.Add(BuildFacts(model, look));
            if (model.HasAntagonists)
                parent.Add(BuildAntagonists(model, look));
            parent.Add(BuildCrew(model, look, departmentOf));
        }

        /// <summary>Kode Mono: names, sentences and numbers.</summary>
        public static Label Text(string text, params string[] classes) => MakeLabel(text, "round-end__text", classes);

        /// <summary>Disket Mono Bold, which draws capitals only: titles, tags and section names.</summary>
        public static Label Caps(string text, params string[] classes) =>
            MakeLabel(text.ToUpperInvariant(), "round-end__caps", classes);

        private static Label MakeLabel(string text, string font, string[] classes)
        {
            Label label = LobbyUi.Text(text, classes);
            label.AddToClassList(font);
            label.pickingMode = PickingMode.Ignore;
            return label;
        }

        /// <summary><see cref="LobbyUi.Box"/>, but clicks go through it: the summary lies over a live round.</summary>
        public static VisualElement Box(params string[] classes)
        {
            VisualElement element = LobbyUi.Box(classes);
            element.pickingMode = PickingMode.Ignore;
            return element;
        }

        /// <summary>One of <c>RoundEnd.uss</c>'s glyphs (<c>round-end__icon--</c><paramref name="glyph"/>).</summary>
        public static VisualElement Icon(string glyph, params string[] classes)
        {
            VisualElement icon = Box(classes);
            icon.AddToClassList("round-end__icon");
            icon.AddToClassList("round-end__icon--" + glyph);
            return icon;
        }

        /// <summary>The winner's glyph: a skull for the operatives, a trophy for the crew; null when nobody won.</summary>
        public static string WinnerGlyph(RoundWinner winner) => winner switch
        {
            RoundWinner.Operatives or RoundWinner.OperativesMinor => "skull",
            RoundWinner.Crew => "trophy",
            _ => null,
        };

        public static VisualElement DestroyedTag(Look look)
        {
            VisualElement tag = Box("round-end__destroyed");
            if (look == Look.Overlay)
                tag.Add(Icon("bomb"));
            tag.Add(Caps("Station destroyed"));
            return tag;
        }

        /// <summary>The viewer's fate in its colour, led by a heart or a skull on the overlay.</summary>
        public static VisualElement Fate(RoundSummaryModel model, Look look)
        {
            VisualElement fate = Box("round-end__fate", FateClass(model.Fate));
            if (look == Look.Overlay && model.Fate is (RoundSummaryModel.FateKind.Alive or RoundSummaryModel.FateKind.Dead))
                fate.Add(Icon(model.Fate == RoundSummaryModel.FateKind.Alive ? "heart" : "skull"));
            fate.Add(look == Look.Overlay ? Text(model.FateText) : Caps(model.FateText));
            return fate;
        }

        private static string FateClass(RoundSummaryModel.FateKind fate) => fate switch
        {
            RoundSummaryModel.FateKind.Alive => "round-end__alive",
            RoundSummaryModel.FateKind.Dead => "round-end__dead",
            _ => "round-end__neutral",
        };

        private static VisualElement BuildResult(RoundSummaryModel model, Look look)
        {
            VisualElement result = Box("round-end__result");
            result.name = "round-end-result";
            if (look == Look.Tab)
                result.Add(Caps("Round result", "round-end__eyebrow"));
            VisualElement row = Box("round-end__result-row");
            row.Add(Caps(model.Title, "round-end__title"));
            if (model.Outcome.StationDestroyed)
                row.Add(DestroyedTag(look));
            result.Add(row);
            result.Add(Text(model.Outcome.Reason, "round-end__reason"));
            if (look == Look.Overlay && WinnerGlyph(model.Outcome.Winner) is { } glyph)
                result.Add(Icon(glyph, "round-end__result-icon"));
            return result;
        }

        private static VisualElement BuildFacts(RoundSummaryModel model, Look look)
        {
            VisualElement facts = Box("round-end__facts");

            VisualElement mode = Fact(facts, "Gamemode", "dice", look, divided: false);
            if (model.ShowConfiguredMode)
            {
                // The admin-configured mode, struck through: the reveal (round-end.md §4).
                Label configured = Text($"<s>{model.Outcome.ConfiguredMode}</s>", "round-end__mode-configured");
                configured.enableRichText = true;
                mode.Add(configured);
                mode.Add(Icon("arrow", "round-end__mode-arrow"));
            }
            mode.Add(Text(string.IsNullOrEmpty(model.Outcome.Mode) ? "Unknown" : model.Outcome.Mode,
                "round-end__mode", "round-end__ellipsis"));

            VisualElement fate = Fact(facts, "Your fate", "user", look, divided: true);
            fate.Add(Fate(model, look));
            fate.Add(Text(look == Look.Overlay ? model.FateNote : model.FateWho, "round-end__fate-who", "round-end__ellipsis"));
            return facts;
        }

        /// <summary>Adds one of the two facts to <paramref name="facts"/> and returns the row its value goes in.</summary>
        private static VisualElement Fact(VisualElement facts, string label, string glyph, Look look, bool divided)
        {
            VisualElement fact = Box("round-end__fact");
            fact.EnableInClassList("round-end__fact--divided", divided);
            VisualElement head = Box("round-end__fact-head");
            if (look == Look.Overlay)
                head.Add(Icon(glyph));
            head.Add(Caps(label, "round-end__eyebrow"));
            fact.Add(head);
            VisualElement value = Box("round-end__fact-value");
            fact.Add(value);
            facts.Add(fact);
            return value;
        }

        private static VisualElement BuildAntagonists(RoundSummaryModel model, Look look)
        {
            VisualElement section = Box("round-end__section");
            section.name = "round-end-antagonists";
            section.Add(SectionHead(model.Outcome.AntagonistLabel, model.AntagonistCount, "skull", look, antagonist: true));

            foreach (RoundOutcomeObjective objective in model.Outcome.Objectives)
                section.Add(ObjectiveRow(objective, look));

            VisualElement grid = Box("round-end__ops-grid");
            foreach (RoundSummaryModel.Row row in model.Antagonists)
                grid.Add(PlayerRow(row, look, antagonist: true, Department.None));
            section.Add(grid);
            return section;
        }

        private static VisualElement ObjectiveRow(RoundOutcomeObjective objective, Look look)
        {
            bool met = objective.Result == ObjectiveResult.Met;
            VisualElement row = Box("round-end__objective");
            if (look == Look.Tab)
                row.Add(Caps("Objective", "round-end__objective-label"));
            row.Add(Text(objective.Text, "round-end__objective-text"));
            VisualElement result = Box("round-end__objective-result", met ? "round-end__alive" : "round-end__dead");
            result.Add(look == Look.Overlay ? Icon(met ? "check" : "x") : Caps(met ? "Met" : "Failed"));
            row.Add(result);
            return row;
        }

        private static VisualElement BuildCrew(RoundSummaryModel model, Look look, Func<string, Department> departmentOf)
        {
            VisualElement crew = Box("round-end__crew");
            crew.name = "round-end-crew";
            crew.Add(SectionHead(model.CrewLabel, model.CrewCount, "users", look, antagonist: false));

            ScrollView roster = new(ScrollViewMode.Vertical) { name = "round-end-roster" };
            roster.AddToClassList("round-end__roster");
            roster.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            if (model.Crew.Count == 0)
                roster.Add(Text("Nobody took a body this round.", "round-end__empty"));
            foreach (RoundSummaryModel.Row row in model.Crew)
                roster.Add(PlayerRow(row, look, antagonist: false, departmentOf?.Invoke(row.Job) ?? Department.None));
            crew.Add(roster);
            if (!string.IsNullOrEmpty(model.Outcome.CrewNote))
                crew.Add(Text(model.Outcome.CrewNote, "round-end__empty", "round-end__note"));
            return crew;
        }

        private static VisualElement SectionHead(string label, string count, string glyph, Look look, bool antagonist)
        {
            VisualElement head = Box("round-end__section-head");
            head.EnableInClassList("round-end__section-head--antag", antagonist);
            if (look == Look.Overlay)
                head.Add(Icon(glyph));
            head.Add(Caps(label, "round-end__eyebrow"));
            head.Add(Text(count, "round-end__section-count"));
            return head;
        }

        /// <summary>
        /// Name, the viewer's YOU tag, job (crew only) and whether they made it. An antagonist's row is half the width
        /// with a danger edge; the tab gives a crew row its <paramref name="department"/>'s colour.
        /// </summary>
        private static VisualElement PlayerRow(RoundSummaryModel.Row row, Look look, bool antagonist, Department department)
        {
            VisualElement element = Box("round-end__row");
            element.EnableInClassList("round-end__row--antag", antagonist);
            element.EnableInClassList("round-end__row--you", row.IsViewer);
            element.EnableInClassList("round-end__row--dead", !row.Alive);
            if (row.IsViewer)
                element.name = "round-end-row-you";
            if (look == Look.Tab && LobbyView.DepartmentClass(department) is { } dept)
            {
                element.AddToClassList("round-end__row--dept");
                element.AddToClassList(dept);
            }

            element.Add(Text(row.Name, "round-end__row-name", "round-end__ellipsis"));
            if (row.IsViewer)
                element.Add(Caps("You", "round-end__you"));
            if (!antagonist)
                element.Add(Text(row.Job, "round-end__row-job", "round-end__ellipsis"));

            // An evacuation has more ends than a heart and a skull can tell apart.
            VisualElement status = Box("round-end__row-status", FateClass(row.Kind));
            status.Add(look == Look.Overlay && row.Fate == EscapeFate.None ? Icon(row.Alive ? "heart" : "skull") : Caps(row.Status));
            element.Add(status);
            return element;
        }
    }
}
