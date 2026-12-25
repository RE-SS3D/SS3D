#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using System;
using System.Collections.Generic;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// Draws the supermatter monitor. Read-only: its only input is opening a row or a gas, which stays on the
    /// client and survives refreshes (rows are reused, never rebuilt, so a click isn't lost to the next snapshot).
    /// </summary>
    public sealed class SupermatterMonitorBinder : IMachineInterfaceBinder
    {
#pragma warning disable CS0067 // Read-only panel: the interface asks for these events.
        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;
#pragma warning restore CS0067

        public event Action CloseRequested;

        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly GlanceableStatusChip _statusChip;
        private readonly VisualElement _countdown;
        private readonly Label _countdownTitle;
        private readonly Label _countdownWords;
        private readonly VisualElement _countdownFill;
        private readonly VisualElement _noPower;
        private readonly Label _gateTitle;
        private readonly Label _gateWords;
        private readonly VisualElement _columns;
        private readonly VisualElement _metricList;
        private readonly GasMixBar _mixBar;
        private readonly VisualElement _gasList;
        private readonly Label _gasSummary;
        private readonly List<MetricRow> _metrics = new();
        private readonly List<GasRow> _gases = new();
        private readonly HashSet<string> _open = new();

        public SupermatterMonitorBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement q = _shell?.ScreenContent ?? root;

            _identity = q.Q<DeviceIdentityBlock>("identity");
            _statusChip = q.Q<GlanceableStatusChip>("status-chip");
            _countdown = q.Q<VisualElement>("countdown");
            _countdownTitle = q.Q<Label>("countdown-title");
            _countdownWords = q.Q<Label>("countdown-words");
            _countdownFill = q.Q<VisualElement>("countdown-fill");
            _noPower = q.Q<VisualElement>("no-power");
            _gateTitle = q.Q<Label>("gate-title");
            _gateWords = q.Q<Label>("gate-words");
            _columns = q.Q<VisualElement>("columns");
            _metricList = q.Q<VisualElement>("metrics");
            _mixBar = q.Q<GasMixBar>("mix-bar");
            _gasList = q.Q<VisualElement>("gas-list");
            _gasSummary = q.Q<Label>("gas-summary");

            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
                _shell.UnpoweredText = "No power";
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not SupermatterMonitorViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.ModelLabel = model.ModelLabel;
                _shell.PowerOk = model.Powered;
            }

            if (_identity != null)
            {
                _identity.Title = "Supermatter";
                _identity.Subtitle = model.Subtitle;
            }

            _statusChip?.SetContent(model.StatusText, model.StatusBadge, model.StatusTone, model.StatusDetail);
            BindCountdown(model);

            bool showData = model.Powered && model.HasCrystal;
            Show(_columns, showData);
            Show(_noPower, !showData);
            if (!showData)
            {
                if (_gateTitle != null)
                {
                    _gateTitle.text = model.Powered ? "No crystal in range" : "Area has no power";
                }

                if (_gateWords != null)
                {
                    _gateWords.text = model.Powered
                        ? "The monitor reads the nearest supermatter crystal"
                        : "The crystal runs on; only the screen is dark";
                }

                return;
            }

            BindMetrics(model.Metrics);
            _mixBar?.SetSegments(model.Segments);
            BindGases(model.Gases);
            if (_gasSummary != null)
            {
                _gasSummary.text = model.GasSummary;
            }
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }
        }

        private void BindCountdown(SupermatterMonitorViewModel model)
        {
            Show(_countdown, model.CountdownVisible);
            if (!model.CountdownVisible)
            {
                return;
            }

            if (_countdownTitle != null)
            {
                _countdownTitle.text = model.CountdownTitle;
            }

            if (_countdownWords != null)
            {
                _countdownWords.text = model.CountdownWords;
            }

            if (_countdownFill != null)
            {
                _countdownFill.style.width = new Length(model.CountdownPercent, LengthUnit.Percent);
            }
        }

        private void BindMetrics(IReadOnlyList<SupermatterMetricView> metrics)
        {
            if (_metricList == null)
            {
                return;
            }

            while (_metrics.Count < metrics.Count)
            {
                var row = new MetricRow(Toggle);
                _metrics.Add(row);
                _metricList.Add(row.Root);
            }

            for (int i = 0; i < _metrics.Count; i++)
            {
                bool used = i < metrics.Count;
                Show(_metrics[i].Root, used);
                if (used)
                {
                    _metrics[i].Bind(metrics[i], _open.Contains(metrics[i].Key));
                }
            }
        }

        private void BindGases(IReadOnlyList<SupermatterGasView> gases)
        {
            if (_gasList == null)
            {
                return;
            }

            while (_gases.Count < gases.Count)
            {
                var row = new GasRow(Toggle);
                _gases.Add(row);
                _gasList.Add(row.Root);
            }

            for (int i = 0; i < _gases.Count; i++)
            {
                bool used = i < gases.Count;
                Show(_gases[i].Root, used);
                if (used)
                {
                    _gases[i].Bind(gases[i], _open.Contains(GasKey(gases[i].Symbol)));
                }
            }
        }

        private void Toggle(string key, Action<bool> apply)
        {
            bool open = !_open.Remove(key);
            if (open)
            {
                _open.Add(key);
            }

            apply(open);
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();

        private static string GasKey(string symbol) => "gas:" + symbol;

        private static void Show(VisualElement element, bool visible)
        {
            if (element != null)
            {
                element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private static Label Text(string className, string text = "")
        {
            var label = new Label(text);
            foreach (string name in className.Split(' '))
            {
                label.AddToClassList(name);
            }

            return label;
        }

        private static void ApplyFill(VisualElement fill, StatusTone tone)
        {
            fill.RemoveFromClassList("sm-fill--info");
            fill.RemoveFromClassList("sm-fill--success");
            fill.RemoveFromClassList("sm-fill--warning");
            fill.RemoveFromClassList("sm-fill--danger");
            fill.RemoveFromClassList("sm-fill--neutral");
            fill.AddToClassList(tone switch
            {
                StatusTone.Success => "sm-fill--success",
                StatusTone.Warning => "sm-fill--warning",
                StatusTone.Danger => "sm-fill--danger",
                StatusTone.Neutral => "sm-fill--neutral",
                _ => "sm-fill--info",
            });
        }

        /// <summary>Fills a factor list, reusing its rows.</summary>
        private static void BindFactors(VisualElement list, List<(VisualElement Row, Label Name, Label Value)> rows, IReadOnlyList<SupermatterFactorView> factors)
        {
            while (rows.Count < factors.Count)
            {
                var row = new VisualElement();
                row.AddToClassList("sm-factor");
                Label name = Text("sm-factor__name font-body");
                Label value = Text("sm-factor__value font-terminal");
                row.Add(name);
                row.Add(value);
                list.Add(row);
                rows.Add((row, name, value));
            }

            for (int i = 0; i < rows.Count; i++)
            {
                bool used = i < factors.Count;
                Show(rows[i].Row, used);
                if (!used)
                {
                    continue;
                }

                rows[i].Name.text = factors[i].Name;
                rows[i].Value.text = factors[i].ValueText;
                StatusToneUtility.ApplyTone(rows[i].Value, factors[i].Tone);
            }
        }

        private sealed class MetricRow
        {
            private readonly Label _name;
            private readonly Label _sub;
            private readonly Label _value;
            private readonly Label _chevron;
            private readonly VisualElement _fill;
            private readonly VisualElement _limit;
            private readonly VisualElement _factors;
            private readonly List<(VisualElement, Label, Label)> _factorRows = new();
            private string _key;
            private bool _hasFactors;

            public MetricRow(Action<string, Action<bool>> toggle)
            {
                Root = new VisualElement();
                Root.AddToClassList("sm-metric");

                var head = new VisualElement();
                head.AddToClassList("sm-metric__head");
                _name = Text("sm-metric__name font-body");
                _sub = Text("sm-metric__sub font-terminal");
                _value = Text("sm-metric__value font-terminal");
                _chevron = Text("sm-chevron font-body");
                head.Add(_name);
                head.Add(_sub);
                head.Add(_value);
                head.Add(_chevron);
                Root.Add(head);

                var bar = new VisualElement();
                bar.AddToClassList("sm-bar");
                var clip = new VisualElement();
                clip.AddToClassList("sm-bar__clip");
                _fill = new VisualElement();
                _fill.AddToClassList("sm-bar__fill");
                clip.Add(_fill);
                bar.Add(clip);
                _limit = new VisualElement();
                _limit.AddToClassList("sm-bar__limit");
                bar.Add(_limit);
                Root.Add(bar);

                _factors = new VisualElement();
                _factors.AddToClassList("sm-factors");
                Root.Add(_factors);

                Root.RegisterCallback<ClickEvent>(_ =>
                {
                    if (_hasFactors)
                    {
                        toggle(_key, SetOpen);
                    }
                });
            }

            public VisualElement Root { get; }

            public void Bind(SupermatterMetricView view, bool open)
            {
                _key = view.Key;
                _hasFactors = view.Factors.Count > 0;
                _name.text = view.Name;
                _sub.text = view.Sub;
                Show(_sub, !string.IsNullOrEmpty(view.Sub));
                _value.text = view.ValueText;
                StatusToneUtility.ApplyTone(_value, view.Tone);
                _fill.style.width = new Length(view.BarPercent, LengthUnit.Percent);
                ApplyFill(_fill, view.Tone);
                Show(_limit, view.LimitPercent >= 0f);
                _limit.style.left = new Length(Math.Max(0f, view.LimitPercent), LengthUnit.Percent);
                BindFactors(_factors, _factorRows, view.Factors);
                SetOpen(open && _hasFactors);
            }

            private void SetOpen(bool open)
            {
                Root.EnableInClassList("sm-metric--open", open);
                Show(_factors, open);
                _chevron.text = !_hasFactors ? string.Empty : open ? "▼" : "►";
            }
        }

        private sealed class GasRow
        {
            private readonly VisualElement _swatch;
            private readonly Label _symbol;
            private readonly Label _name;
            private readonly Label _percent;
            private readonly Label _chevron;
            private readonly Label _words;
            private readonly VisualElement _body;
            private readonly VisualElement _effects;
            private readonly List<(VisualElement, Label, Label)> _effectRows = new();
            private string _key;

            public GasRow(Action<string, Action<bool>> toggle)
            {
                Root = new VisualElement();
                Root.AddToClassList("sm-gas");

                var head = new VisualElement();
                head.AddToClassList("sm-gas__head");
                _swatch = new VisualElement();
                _swatch.AddToClassList("sm-gas__swatch");
                _symbol = Text("sm-gas__symbol font-terminal");
                _name = Text("sm-gas__name font-body");
                _percent = Text("sm-gas__pct font-terminal");
                _chevron = Text("sm-chevron font-body");
                head.Add(_swatch);
                head.Add(_symbol);
                head.Add(_name);
                head.Add(_percent);
                head.Add(_chevron);
                Root.Add(head);

                _body = new VisualElement();
                _body.AddToClassList("sm-factors");
                _words = Text("sm-gas__words font-body");
                _body.Add(_words);
                _body.Add(Text("sm-gas__at font-terminal", "At 100 %"));
                _effects = new VisualElement();
                _body.Add(_effects);
                Root.Add(_body);

                Root.RegisterCallback<ClickEvent>(_ => toggle(_key, SetOpen));
            }

            public VisualElement Root { get; }

            public void Bind(SupermatterGasView view, bool open)
            {
                _key = GasKey(view.Symbol);
                _swatch.style.backgroundColor = view.Color;
                _symbol.text = view.Symbol;
                _name.text = view.Name;
                _percent.text = view.PercentText;
                _words.text = view.Words;
                BindFactors(_effects, _effectRows, view.Effects);
                SetOpen(open);
            }

            private void SetOpen(bool open)
            {
                Root.EnableInClassList("sm-gas--open", open);
                Show(_body, open);
                _chevron.text = open ? "▼" : "►";
            }
        }
    }
}
