using System;
using System.Collections.Generic;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// The gas analyzer's screen: a verdict, the pressure as the one big number, and the gases. It has no controls. Built
    /// from the gravity generator page's classes and the gas panels' own mix bar and rows.
    /// </summary>
    public sealed class GasAnalyzerBinder : IMachineInterfaceBinder
    {
#pragma warning disable CS0067 // A readout has no controls; the interface asks for these events.
        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;
#pragma warning restore CS0067

        public event Action CloseRequested;

        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly GlanceableStatusChip _statusChip;
        private readonly Label _pressure;
        private readonly VisualElement _liveTag;
        private readonly Label _liveText;
        private readonly Label _temperature;
        private readonly Label _amount;
        private readonly GasMixBar _mixBar;
        private readonly VisualElement _gasList;
        private readonly Label _noGas;
        private readonly List<GasCompositionRow> _rows = new();

        public GasAnalyzerBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement screen = _shell?.ScreenContent ?? root;
            _identity = screen.Q<DeviceIdentityBlock>("identity");
            _statusChip = screen.Q<GlanceableStatusChip>("status-chip");
            _pressure = screen.Q<Label>("pressure");
            _liveTag = screen.Q<VisualElement>("live-tag");
            _liveText = screen.Q<Label>("live-text");
            _temperature = screen.Q<Label>("temperature");
            _amount = screen.Q<Label>("amount");
            _mixBar = screen.Q<GasMixBar>("mix-bar");
            _gasList = screen.Q<VisualElement>("gas-list");
            _noGas = screen.Q<Label>("no-gas");
            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not GasAnalyzerInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.ModelLabel = model.ModelLabel;
                _shell.PowerOk = true;
            }

            if (_identity != null)
            {
                _identity.Title = model.Title;
                _identity.Subtitle = model.Subtitle;
            }

            _statusChip?.SetContent(model.StatusHeadline, model.StatusBadgeText, model.StatusTone, model.StatusSubline);
            SetText(_pressure, model.PressureText);
            SetText(_temperature, model.TemperatureText);
            SetText(_amount, model.AmountText);
            SetText(_liveText, model.Live ? "Live" : "Last reading");
            _liveTag?.EnableInClassList("gravity-tag--ok", model.Live);
            _liveTag?.EnableInClassList("gravity-tag--warn", !model.Live);
            _mixBar?.SetSegments(model.Segments);
            BindGases(model.Gases);
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }
        }

        private static void SetText(Label label, string text)
        {
            if (label != null)
            {
                label.text = text;
            }
        }

        private void BindGases(IReadOnlyList<GasCompositionRowView> gases)
        {
            _noGas?.EnableInClassList("gravity-hidden", gases.Count > 0);
            _mixBar?.EnableInClassList("gravity-hidden", gases.Count == 0);
            if (_gasList == null)
            {
                return;
            }

            while (_rows.Count < gases.Count)
            {
                GasCompositionRow row = new();
                _rows.Add(row);
                _gasList.Add(row);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].EnableInClassList("gravity-hidden", i >= gases.Count);
                if (i < gases.Count)
                {
                    _rows[i].Bind(gases[i]);
                }
            }
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();
    }
}
