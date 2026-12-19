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
    /// and the recipes spot; the vessel on the right. Tap tiles and amount buttons are rebuilt only when their content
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
        private readonly VisualElement _recipes;
        private readonly Label _vesselTitle;
        private readonly VisualElement _vesselFilled;
        private readonly VisualElement _vesselEmpty;
        private readonly Label _emptyHint;
        private readonly VisualElement _beakerGlass;
        private readonly Label _beakerTotal;
        private readonly Label _beakerUnit;
        private readonly VisualElement _contentRows;
        private readonly Label _temperature;
        private readonly VisualElement _fullTag;
        private readonly SteelButton _takeOut;

        private readonly List<VisualElement> _tiles = new();
        private readonly List<VisualElement> _amountItems = new();
        private string _tapSignature;
        private string _amountSignature;
        private string _contentSignature;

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
            _recipes = q.Q<VisualElement>("recipes-section");
            _vesselTitle = q.Q<Label>("vessel-title");
            _vesselFilled = q.Q<VisualElement>("vessel-filled");
            _vesselEmpty = q.Q<VisualElement>("vessel-empty");
            _emptyHint = q.Q<Label>("empty-hint");
            _beakerGlass = q.Q<VisualElement>("beaker-glass");
            _beakerTotal = q.Q<Label>("beaker-total");
            _beakerUnit = q.Q<Label>("beaker-unit");
            _contentRows = q.Q<VisualElement>("content-rows");
            _temperature = q.Q<Label>("temperature");
            _fullTag = q.Q<VisualElement>("full-tag");
            _takeOut = q.Q<SteelButton>("take-out-button");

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
            Show(_recipes, !model.Drinks);
            BindVessel(model);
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
            SetText(_tapsHint, model.TapsHint);
        }

        private VisualElement Tile(DispenserReagentRow tap, int index)
        {
            var tile = new VisualElement { name = "tap-" + index };
            tile.AddToClassList("dispenser-tile");
            tile.style.borderLeftColor = (Color)tap.Color;
            tile.Add(Swatch(tap.Color));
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

            Show(_amountRow, _amountItems.Count > 0);
            _amountRow.SetEnabled(model.AmountsEnabled);
            SetText(_amountsHint, model.AmountsHint);
        }

        private void BindCharge(ReagentDispenserInterfaceViewModel model)
        {
            if (_chargeFill != null)
            {
                _chargeFill.style.width = Length.Percent(model.ChargeFraction * 100f);
            }

            _chargeBar?.EnableInClassList("dispenser-bar--low", model.ChargeLow);
            SetText(_chargeHint, model.ChargeWords);
            SetText(_pourWords, model.PourWords);
            Show(_pourWords, !string.IsNullOrEmpty(model.PourWords));
        }

        private void BindVessel(ReagentDispenserInterfaceViewModel model)
        {
            SetText(_vesselTitle, model.VesselTitle);
            Show(_vesselFilled, model.HasVessel);
            Show(_vesselEmpty, !model.HasVessel);
            SetText(_emptyHint, model.EmptySlotWords);
            if (!model.HasVessel)
            {
                return;
            }

            SetText(_beakerTotal, ReagentDispenserInterfaceSnapshotMapper.Ml(model.VolumeMl));
            SetText(_beakerUnit, "/ " + ReagentDispenserInterfaceSnapshotMapper.Ml(model.CapacityMl) + " mL");
            SetText(_temperature, model.TemperatureWords);
            Show(_fullTag, model.VesselFull);

            var signature = new StringBuilder().Append(model.CapacityMl).Append(':');
            foreach (DispenserReagentRow part in model.Contents)
            {
                signature.Append(part.Name).Append('=').Append(ReagentDispenserInterfaceSnapshotMapper.Ml(part.Ml)).Append(';');
            }

            // Nothing here is clickable, but rebuilding only on a change keeps the 5 Hz refresh cheap.
            if (signature.ToString() == _contentSignature)
            {
                return;
            }

            _contentSignature = signature.ToString();
            _beakerGlass?.Clear();
            _contentRows?.Clear();
            // Bottom up, the first part lowest; each band its share of the glass, never past its top in sum, since the
            // glass doesn't clip (machine-interface Pitfalls: overflow and rounding on one element draw white).
            float filled = 0f;
            for (int i = 0; i < model.Contents.Length && _beakerGlass != null; i++)
            {
                var band = new VisualElement();
                band.AddToClassList("dispenser-beaker__band");
                band.EnableInClassList("dispenser-beaker__band--bottom", i == 0);
                band.style.backgroundColor = (Color)model.Contents[i].Color;
                float share = model.CapacityMl > 0f ? Mathf.Clamp01(model.Contents[i].Ml / model.CapacityMl) * 100f : 0f;
                share = Mathf.Min(share, Mathf.Max(0f, 100f - filled));
                filled += share;
                band.style.height = Length.Percent(share);
                // The glass stacks from its bottom (justify flex-end), so each part goes above the last.
                _beakerGlass.Insert(0, band);
            }

            if (_contentRows == null)
            {
                return;
            }

            if (model.Contents.Length == 0)
            {
                var empty = new Label("Empty");
                empty.AddToClassList("dispenser-hint");
                _contentRows.Add(empty);
            }

            foreach (DispenserReagentRow part in model.Contents)
            {
                var row = new VisualElement();
                row.AddToClassList("dispenser-holds");
                row.Add(Swatch(part.Color));
                var name = new Label(part.Name);
                name.AddToClassList("dispenser-holds__name");
                row.Add(name);
                var amount = new Label(ReagentDispenserInterfaceSnapshotMapper.Ml(part.Ml) + " mL");
                amount.AddToClassList("dispenser-holds__n");
                row.Add(amount);
                _contentRows.Add(row);
            }
        }

        private static VisualElement Swatch(Color32 color)
        {
            var swatch = new VisualElement();
            swatch.AddToClassList("dispenser-swatch");
            swatch.style.backgroundColor = (Color)color;
            return swatch;
        }

        private static void SetText(Label label, string text)
        {
            if (label != null)
            {
                label.text = text;
            }
        }

        private static void Show(VisualElement element, bool shown)
        {
            if (element != null)
            {
                element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();

        private void HandleTakeOut() => ActionControlChanged?.Invoke(MachineInterfaceControlIds.Dispenser.TakeOut, 0);
    }
}
