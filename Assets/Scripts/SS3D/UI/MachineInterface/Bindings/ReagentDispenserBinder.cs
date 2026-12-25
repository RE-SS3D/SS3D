using System;
using System.Collections.Generic;
using System.Text;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// The reagent dispenser's panel (UI bible "Reagent dispensers"): taps on the left with the vessel's amounts, the charge
    /// or, on its own tab, the recipe book; the vessel on the right. Tap tiles and amount buttons are rebuilt only when their content
    /// changes, since the panel refreshes several times a second and a rebuilt button loses its click.
    /// </summary>
    public sealed class ReagentDispenserBinder : IMachineInterfaceBinder
    {
        public event Action CloseRequested;

        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;

        private const string Drinks = "dispenser-interface--drinks";
        private const string On = "is-on";

        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly GlanceableStatusChip _statusChip;
        private readonly VisualElement _tapGrid;
        private readonly Label _tapsHint;
        private readonly VisualElement _amountRow;
        private readonly Label _amountsHint;
        private readonly VisualElement _chargeFill;
        private readonly VisualElement _chargeBar;
        private readonly Label _chargeHint;
        private readonly Label _pourWords;
        private readonly SteelButton _takeOut;
        private readonly VesselPanelView _vessel;
        private readonly DispenserRecipeBookView _book;

        private readonly List<VisualElement> _tiles = new();
        private readonly List<VisualElement> _amountItems = new();
        private string _tapSignature;
        private string _amountSignature;

        public ReagentDispenserBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement q = _shell?.ScreenContent ?? root;

            _identity = q.Q<DeviceIdentityBlock>("identity");
            _statusChip = q.Q<GlanceableStatusChip>("status-chip");
            _tapGrid = q.Q<VisualElement>("tap-grid");
            _tapsHint = q.Q<Label>("taps-hint");
            _amountRow = q.Q<VisualElement>("amount-row");
            _amountsHint = q.Q<Label>("amounts-hint");
            _chargeBar = q.Q<VisualElement>("charge-bar");
            _chargeFill = q.Q<VisualElement>("charge-fill");
            _chargeHint = q.Q<Label>("charge-hint");
            _pourWords = q.Q<Label>("pour-words");
            _takeOut = q.Q<SteelButton>("take-out-button");
            _vessel = new VesselPanelView(q);
            _book = new DispenserRecipeBookView(q);

            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
                _shell.UnpoweredText = "No power";
            }

            if (_takeOut != null)
            {
                _takeOut.Clicked += HandleTakeOut;
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not ReagentDispenserInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.ModelLabel = model.ModelLabel;
                // Without power the whole screen goes dark instead (MachineInterfaceBehaviour.ScreenPowered).
                _shell.PowerOk = true;
                _shell.EnableInClassList(Drinks, model.Drinks);
            }

            if (_identity != null)
            {
                _identity.Title = model.Title;
                _identity.Subtitle = model.Subtitle;
            }

            _statusChip?.SetContent(model.StatusHeadline, string.Empty, model.StatusTone, model.StatusWords);

            BindTaps(model);
            BindAmounts(model);
            BindCharge(model);
            _book.Bind(model.Medicines, model.Steps);
            _vessel.Bind(model.Vessel);
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }

            if (_takeOut != null)
            {
                _takeOut.Clicked -= HandleTakeOut;
            }

            _book.Disconnect();
        }

        private void BindTaps(ReagentDispenserInterfaceViewModel model)
        {
            if (_tapGrid == null)
            {
                return;
            }

            var signature = new StringBuilder();
            foreach (DispenserReagentRow tap in model.Taps)
            {
                signature.Append(tap.Name).Append('|').Append(tap.Color.r).Append(',').Append(tap.Color.g).Append(',').Append(tap.Color.b).Append(';');
            }

            if (signature.ToString() != _tapSignature)
            {
                _tapSignature = signature.ToString();
                _tapGrid.Clear();
                _tiles.Clear();
                for (int i = 0; i < model.Taps.Length; i++)
                {
                    VisualElement tile = Tile(model.Taps[i], i);
                    _tiles.Add(tile);
                    _tapGrid.Add(tile);
                }
            }

            for (int i = 0; i < _tiles.Count; i++)
            {
                _tiles[i].EnableInClassList(On, i == model.LitTap);
            }

            _tapGrid.SetEnabled(model.TapsEnabled);
            VesselPanelView.SetText(_tapsHint, model.TapsHint);
        }

        private VisualElement Tile(DispenserReagentRow tap, int index)
        {
            var tile = new VisualElement { name = "tap-" + index };
            tile.AddToClassList("dispenser-tile");
            var edge = new DataColourFill(tap.Color);
            edge.AddToClassList("dispenser-tile__edge");
            tile.Add(edge);
            tile.Add(VesselPanelView.Swatch(tap.Color));
            var label = new Label(tap.Name);
            label.AddToClassList("dispenser-tile__name");
            tile.Add(label);
            tile.RegisterCallback<ClickEvent>(_ => ActionControlChanged?.Invoke(MachineInterfaceControlIds.Dispenser.Tap, index));
            return tile;
        }

        private void BindAmounts(ReagentDispenserInterfaceViewModel model)
        {
            if (_amountRow == null)
            {
                return;
            }

            // With no vessel the last vessel's amounts stay, greyed, as the bible's "no vessel" state shows them.
            if (model.StepsMl.Length > 0)
            {
                string signature = string.Join(",", model.StepsMl);
                if (signature != _amountSignature)
                {
                    _amountSignature = signature;
                    _amountRow.Clear();
                    _amountItems.Clear();
                    for (int i = 0; i < model.StepsMl.Length; i++)
                    {
                        int step = i;
                        var item = new VisualElement();
                        item.AddToClassList("dispenser-seg__item");
                        var text = new Label(model.StepsMl[i].ToString());
                        text.AddToClassList("dispenser-seg__text");
                        item.Add(text);
                        item.RegisterCallback<ClickEvent>(_ => ActionControlChanged?.Invoke(MachineInterfaceControlIds.Dispenser.Amount, step));
                        _amountItems.Add(item);
                        _amountRow.Add(item);
                    }
                }
            }

            for (int i = 0; i < _amountItems.Count; i++)
            {
                _amountItems[i].EnableInClassList(On, i == model.StepIndex);
            }

            VesselPanelView.Show(_amountRow, _amountItems.Count > 0);
            _amountRow.SetEnabled(model.AmountsEnabled);
            VesselPanelView.SetText(_amountsHint, model.AmountsHint);
        }

        private void BindCharge(ReagentDispenserInterfaceViewModel model)
        {
            if (_chargeFill != null)
            {
                _chargeFill.style.width = Length.Percent(model.ChargeFraction * 100f);
            }

            _chargeBar?.EnableInClassList("dispenser-bar--low", model.ChargeLow);
            VesselPanelView.SetText(_chargeHint, model.ChargeWords);
            VesselPanelView.SetText(_pourWords, model.PourWords);
            VesselPanelView.Show(_pourWords, !string.IsNullOrEmpty(model.PourWords));
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();

        private void HandleTakeOut() => ActionControlChanged?.Invoke(MachineInterfaceControlIds.Dispenser.TakeOut, 0);
    }
}
