using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Inputs;
using SS3D.Systems.Rounds;
using SS3D.UI.Shell;
using SS3D.UI.Shell.RoundEnd;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// The in-round summary (<c>round-end.md</c> §5, effort Decision 4) on the UiShell Overlay layer: a solid,
    /// centred panel, as tall as its content, that only takes the pointer over itself, so movement and combat stay
    /// live. It collapses to a top banner (chevron or Tab). Drawn as the UI bible's <c>#gameplay/round-end</c>.
    /// Presentation only; <see cref="RoundEndUiSubSystem"/> drives it.
    /// </summary>
    public sealed class RoundEndOverlay : IUiSurface
    {
        private const long HeldPulseMs = 600;

        private readonly RoundEndAssetCatalog _catalog;
        private readonly List<CountdownParts> _countdowns = new();
        private readonly List<VisualElement> _progressFills = new();
        private readonly List<Label> _restartNotices = new();
        private readonly List<(VisualElement Element, IVisualElementScheduledItem Item)> _pulses = new();

        private VisualElement _root;
        private VisualElement _panel;
        private VisualElement _banner;
        private Label _paused;
        private int _shownRoundId = -1;
        private int _secondsLeft;
        private bool _held;

        public RoundEndOverlay(RoundEndAssetCatalog catalog)
        {
            _catalog = catalog;
        }

        /// <summary>The chevron was clicked.</summary>
        public event Action CollapseToggleRequested;

        public bool IsAttached => _root != null;

        public bool IsVisible => _root != null && _root.style.display == DisplayStyle.Flex;

        public bool IsCollapsed { get; private set; }

        /// <summary>The overlay's root, for automation.</summary>
        public VisualElement Root => _root;

        /// <summary>The panel and the banner each carry one: a clock (a pause while held) and the time left.</summary>
        private readonly struct CountdownParts
        {
            public readonly VisualElement Row;
            public readonly VisualElement Icon;
            public readonly Label Text;

            public CountdownParts(VisualElement row, VisualElement icon, Label text)
            {
                Row = row;
                Icon = icon;
                Text = text;
            }
        }

        public void Attach(VisualElement layerRoot)
        {
            if (_root != null)
                return;

            _root = new VisualElement { name = "round-end-overlay", pickingMode = PickingMode.Ignore };
            _root.AddToClassList(RoundSummaryView.RootClass);
            _root.AddToClassList("round-end--overlay");
            if (_catalog != null && _catalog.Style != null)
                _root.styleSheets.Add(_catalog.Style);
            _root.style.display = DisplayStyle.None;
            _root.RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            layerRoot.Add(_root);
        }

        private void OnGeometryChanged(GeometryChangedEvent evt)
        {
            _root.EnableInClassList("round-end--compact", evt.newRect.height <= 720f);
        }

        public void Detach()
        {
            StopPulses();
            _root?.RemoveFromHierarchy();
            _root = null;
            _panel = null;
            _banner = null;
            _shownRoundId = -1;
        }

        /// <summary>Shows <paramref name="model"/>, rebuilding only when it is a different round.</summary>
        public void Show(RoundSummaryModel model, int secondsLeft, bool held)
        {
            if (_root == null)
                return;

            bool arriving = !IsVisible;
            _root.style.display = DisplayStyle.Flex;
            if (_shownRoundId != model.Outcome.RoundId || _panel == null)
            {
                Build(model, secondsLeft, held);
                _shownRoundId = model.Outcome.RoundId;
                arriving = true;
            }
            else if (secondsLeft != _secondsLeft || held != _held)
            {
                SetCountdown(secondsLeft, held);
            }

            if (!arriving)
                return;

            ApplyCollapsed();
            PlayArrival();
        }

        /// <summary>The server restarts after this round. It can change while the summary is up: an admin may ask or call it off.</summary>
        public void ShowRestart(bool restarts)
        {
            foreach (Label notice in _restartNotices)
                notice.style.display = restarts ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void Hide()
        {
            if (!IsVisible)
                return;

            _root.style.display = DisplayStyle.None;
            IsCollapsed = false;
            StopPulses();
            _shownRoundId = -1;
        }

        public void SetCollapsed(bool collapsed)
        {
            if (IsCollapsed == collapsed)
                return;

            IsCollapsed = collapsed;
            ApplyCollapsed();
            UiMotion.Enter(collapsed ? _banner : _panel);
        }

        private void SetCountdown(int secondsLeft, bool held)
        {
            _secondsLeft = secondsLeft;
            _held = held;

            foreach (CountdownParts countdown in _countdowns)
            {
                countdown.Text.text = RoundSummaryModel.Countdown(secondsLeft, held, shortForm: true);
                countdown.Row.EnableInClassList("round-end__countdown--held", held);
                countdown.Icon.EnableInClassList("round-end__icon--clock", !held);
                countdown.Icon.EnableInClassList("round-end__icon--pause", held);
            }

            foreach (VisualElement fill in _progressFills)
            {
                fill.style.width = Length.Percent(RoundSummaryModel.Progress(secondsLeft, held) * 100f);
                fill.EnableInClassList("round-end__progress-fill--held", held);
            }

            _paused.style.display = held ? DisplayStyle.Flex : DisplayStyle.None;
            PulseWhileHeld(held);
        }

        /// <summary>A held beat is the one thing here waiting on somebody, so it alone keeps moving.</summary>
        private void PulseWhileHeld(bool held)
        {
            if (held == _pulses.Count > 0)
                return;

            if (!held)
            {
                StopPulses();
                return;
            }

            _pulses.Add((_paused, UiMotion.Pulse(_paused, HeldPulseMs)));
            foreach (CountdownParts countdown in _countdowns)
                _pulses.Add((countdown.Icon, UiMotion.Pulse(countdown.Icon, HeldPulseMs)));
        }

        private void StopPulses()
        {
            foreach ((VisualElement element, IVisualElementScheduledItem item) in _pulses)
                UiMotion.StopPulse(element, item);
            _pulses.Clear();
        }

        private void ApplyCollapsed()
        {
            if (_panel == null)
                return;

            _panel.style.display = IsCollapsed ? DisplayStyle.None : DisplayStyle.Flex;
            _banner.style.display = IsCollapsed ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>The panel fades in, its title slides in, the winner's glyph stamps down and the rows follow in turn.</summary>
        private void PlayArrival()
        {
            UiMotion.Enter(IsCollapsed ? _banner : _panel);
            UiMotion.Enter(_panel.Q(className: "round-end__title"), 80);
            UiMotion.Enter(_panel.Q(className: "round-end__result-icon"), 200);
            UiMotion.Enter(_panel.Q(className: "round-end__destroyed"), 320);

            long delay = 140;
            foreach (VisualElement row in _panel.Query().Where(e =>
                e.ClassListContains("round-end__objective") || e.ClassListContains("round-end__row")).ToList())
            {
                UiMotion.Enter(row, delay);
                delay = Math.Min(delay + 30, 500);
            }
        }

        private void Build(RoundSummaryModel model, int secondsLeft, bool held)
        {
            StopPulses();
            _countdowns.Clear();
            _progressFills.Clear();
            _restartNotices.Clear();
            _root.Clear();
            RoundSummaryView.ApplyWinner(_root, model.Outcome.Winner);
            _panel = BuildPanel(model);
            _banner = BuildBanner(model);
            // The frame keeps the panel off the HUD: it ends above the hands strip, and the panel only shrinks into it.
            VisualElement frame = RoundSummaryView.Box("round-end__frame");
            frame.Add(_panel);
            frame.Add(_banner);
            _root.Add(frame);
            SetCountdown(secondsLeft, held);
        }

        private VisualElement BuildPanel(RoundSummaryModel model)
        {
            VisualElement panel = new() { name = "round-end-panel" };
            panel.AddToClassList("round-end__panel");

            VisualElement header = RoundSummaryView.Box("round-end__header");
            header.Add(RoundSummaryView.Icon("clock"));
            header.Add(RoundSummaryView.Caps($"Round {model.Outcome.RoundId}", "round-end__eyebrow"));
            header.Add(RoundSummaryView.Text(RoundOutcomeText.Duration(model.Outcome.DurationSeconds), "round-end__header-time"));
            header.Add(RoundSummaryView.Box("round-end__spacer"));
            _paused = RoundSummaryView.Caps("Paused", "round-end__paused");
            _paused.name = "round-end-paused";
            header.Add(_paused);
            header.Add(Countdown());
            header.Add(Chevron("round-end-collapse", up: true, $"Collapse ({SummaryKey()})"));
            panel.Add(header);
            panel.Add(Progress());

            RoundSummaryView.BuildBody(panel, model, RoundSummaryView.Look.Overlay);

            VisualElement footer = RoundSummaryView.Box("round-end__footer");
            footer.Add(RoundSummaryView.Caps(SummaryKey(), "round-end__key"));
            footer.Add(RoundSummaryView.Text("Collapse", "round-end__hint"));
            footer.Add(RoundSummaryView.Box("round-end__spacer"));
            footer.Add(RestartNotice());
            panel.Add(footer);
            return panel;
        }

        private VisualElement BuildBanner(RoundSummaryModel model)
        {
            VisualElement banner = new() { name = "round-end-banner" };
            banner.AddToClassList("round-end__banner");

            VisualElement row = RoundSummaryView.Box("round-end__banner-row");

            VisualElement result = RoundSummaryView.Box("round-end__banner-result");
            if (RoundSummaryView.WinnerGlyph(model.Outcome.Winner) is { } glyph)
                result.Add(RoundSummaryView.Icon(glyph));
            result.Add(RoundSummaryView.Caps(model.Title, "round-end__title"));
            row.Add(result);

            VisualElement body = RoundSummaryView.Box("round-end__banner-body");
            if (model.Outcome.StationDestroyed)
                body.Add(RoundSummaryView.DestroyedTag(RoundSummaryView.Look.Overlay));
            body.Add(RoundSummaryView.Text(model.Outcome.Mode, "round-end__banner-text", "round-end__ellipsis"));
            body.Add(RoundSummaryView.Text("·", "round-end__banner-text"));
            body.Add(RoundSummaryView.Text("You:", "round-end__hint"));
            body.Add(RoundSummaryView.Fate(model, RoundSummaryView.Look.Overlay));
            row.Add(body);

            VisualElement end = RoundSummaryView.Box("round-end__banner-end");
            end.Add(RestartNotice());
            end.Add(Countdown());
            end.Add(Chevron("round-end-expand", up: false, $"Expand ({SummaryKey()})"));
            row.Add(end);

            banner.Add(row);
            banner.Add(Progress());
            return banner;
        }

        /// <summary>The key that collapses the summary, as the player has it bound.</summary>
        private static string SummaryKey() => SubSystems.TryGet(out InputSubSystem input)
            ? KeybindRules.DisplayName(input.ToggleRoundSummary.bindings[0].effectivePath, null)
            : "Tab";

        /// <summary>Hidden until <see cref="ShowRestart"/>.</summary>
        private Label RestartNotice()
        {
            Label label = RoundSummaryView.Caps("Server restarts after this round", "round-end__restart");
            label.name = "round-end-restart";
            label.style.display = DisplayStyle.None;
            _restartNotices.Add(label);
            return label;
        }

        private VisualElement Countdown()
        {
            VisualElement row = RoundSummaryView.Box("round-end__countdown");
            VisualElement icon = RoundSummaryView.Icon("clock");
            Label text = RoundSummaryView.Text("");
            text.name = "round-end-countdown";
            row.Add(icon);
            row.Add(text);
            _countdowns.Add(new CountdownParts(row, icon, text));
            return row;
        }

        private VisualElement Progress()
        {
            VisualElement track = RoundSummaryView.Box("round-end__progress");
            VisualElement fill = RoundSummaryView.Box("round-end__progress-fill");
            fill.name = "round-end-progress-fill";
            track.Add(fill);
            _progressFills.Add(fill);
            return track;
        }

        private Button Chevron(string name, bool up, string tooltip)
        {
            Button button = new(() => CollapseToggleRequested?.Invoke()) { name = name, text = "", tooltip = tooltip };
            button.AddToClassList("round-end__chevron");
            button.focusable = false;
            button.Add(RoundSummaryView.Icon(up ? "chevron-up" : "chevron-down"));
            return button;
        }
    }
}
