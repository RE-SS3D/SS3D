using System;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>The seed extractor's panel: a row for each pile of seeds, in the dispensers' look; a press on one takes a packet.</summary>
    public sealed class SeedExtractorBinder : IMachineInterfaceBinder
    {
        public event Action<byte, bool> BoolControlChanged
        {
            add { }
            remove { }
        }

        public event Action<byte, float> NumericControlChanged
        {
            add { }
            remove { }
        }

        public event Action<byte, int> ActionControlChanged;

        public event Action CloseRequested;

        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly GlanceableStatusChip _statusChip;
        private readonly VisualElement _rows;
        private readonly VisualElement _scroll;
        private readonly VisualElement _empty;
        private string _signature;

        public SeedExtractorBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement screen = _shell?.ScreenContent ?? root;
            _identity = screen.Q<DeviceIdentityBlock>("identity");
            _statusChip = screen.Q<GlanceableStatusChip>("status-chip");
            _scroll = screen.Q<VisualElement>("seed-scroll");
            _rows = screen.Q<VisualElement>("seed-rows");
            _empty = screen.Q<VisualElement>("seed-empty");
            if (_shell != null)
            {
                _shell.CloseClicked += HandleClose;
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not SeedExtractorInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                // Without power the whole screen goes dark instead (MachineInterfaceBehaviour.ScreenPowered).
                _shell.PowerOk = true;
            }

            if (_identity != null)
            {
                _identity.Subtitle = model.Subtitle;
            }

            _statusChip?.SetContent(model.StatusHeadline, string.Empty, model.StatusTone, model.StatusWords);
            VesselPanelView.Show(_scroll, model.Rows.Count > 0);
            VesselPanelView.Show(_empty, model.Rows.Count == 0);
            BindRows(model);
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleClose;
            }
        }

        // It refreshes several times a second: rows are made anew only when one changed, or a press would lose its row.
        private void BindRows(SeedExtractorInterfaceViewModel model)
        {
            var signature = new System.Text.StringBuilder();
            foreach (SeedPileRow row in model.Rows)
            {
                signature.Append(row.Id).Append(row.Count).Append('|');
            }

            if (_rows == null || signature.ToString() == _signature)
            {
                return;
            }

            _signature = signature.ToString();
            _rows.Clear();
            foreach (SeedPileRow row in model.Rows)
            {
                int pile = row.Id;
                var tile = new VisualElement { name = "pile-" + pile };
                tile.AddToClassList("dispenser-tile");
                var words = new VisualElement { pickingMode = PickingMode.Ignore };
                words.AddToClassList("seed-pile__words");
                words.Add(VesselPanelView.Text(row.Name, "seed-pile__name"));
                words.Add(VesselPanelView.Text(row.Numbers, "seed-pile__numbers"));
                tile.Add(words);
                tile.Add(VesselPanelView.Text(row.Count, "seed-pile__count"));
                tile.RegisterCallback<ClickEvent>(_ => ActionControlChanged?.Invoke(MachineInterfaceControlIds.SeedExtractor.Take, pile));
                _rows.Add(tile);
            }
        }

        private void HandleClose() => CloseRequested?.Invoke();
    }
}
