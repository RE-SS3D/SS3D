using System;
using System.Collections.Generic;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>The plant analyzer's screen: a verdict and five lists of rows, in the dispensers' look. It has no controls.</summary>
    public sealed class PlantAnalyzerBinder : IMachineInterfaceBinder
    {
#pragma warning disable CS0067 // A readout has no controls; the interface asks for these events.
        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;
#pragma warning restore CS0067

        public event Action CloseRequested;

        private readonly VisualElement _root;
        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly GlanceableStatusChip _statusChip;

        public PlantAnalyzerBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            _root = _shell?.ScreenContent ?? root;
            _identity = _root.Q<DeviceIdentityBlock>("identity");
            _statusChip = _root.Q<GlanceableStatusChip>("status-chip");
            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not PlantAnalyzerInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.PowerOk = true;
            }

            if (_identity != null)
            {
                _identity.Title = model.Title;
                _identity.Subtitle = model.Subtitle;
            }

            _statusChip?.SetContent(model.StatusHeadline, string.Empty, model.StatusTone, model.StatusWords);
            Fill("numbers-section", "number-rows", model.HasPlant, model.Numbers);
            Fill("tray-section", "tray-rows", model.IsTray, model.Tray);

            Fill("genes-section", "gene-rows", model.HasPlant, model.Genes);
            Fill("mutations-section", "mutation-rows", model.HasPlant, model.Mutations);

            VisualElement reagents = Section("reagents-section", "reagent-rows", model.HasPlant);
            foreach (DispenserReagentRow reagent in model.Reagents)
            {
                VisualElement row = Row(reagent.Name, ReagentDispenserInterfaceSnapshotMapper.Ml(reagent.Ml) + " mL");
                row.Insert(0, VesselPanelView.Swatch(reagent.Color));
                reagents?.Add(row);
            }

            None(reagents, model.Reagents.Length);
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }
        }

        private static VisualElement Row(string name, string value)
        {
            var row = new VisualElement();
            row.AddToClassList("dispenser-holds");
            row.Add(VesselPanelView.Text(name, "dispenser-holds__name"));
            row.Add(VesselPanelView.Text(value, "dispenser-holds__n"));
            return row;
        }

        private static void None(VisualElement rows, int count)
        {
            if (count == 0)
            {
                rows?.Add(VesselPanelView.Text("None", "dispenser-hint"));
            }
        }

        private void Fill(string section, string rows, bool shown, IReadOnlyList<(string Name, string Value)> values)
        {
            VisualElement list = Section(section, rows, shown);
            foreach ((string name, string value) in values)
            {
                list?.Add(Row(name, value));
            }
        }

        private void Fill(string section, string rows, bool shown, IReadOnlyList<string> names)
        {
            VisualElement list = Section(section, rows, shown);
            foreach (string name in names)
            {
                list?.Add(Row(name, string.Empty));
            }

            None(list, names.Count);
        }

        // Nothing in it is clickable and it refreshes twice a second, so its rows are made anew.
        private VisualElement Section(string section, string rows, bool shown)
        {
            VesselPanelView.Show(_root.Q<VisualElement>(section), shown);
            VisualElement list = _root.Q<VisualElement>(rows);
            list?.Clear();
            return list;
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();
    }
}
