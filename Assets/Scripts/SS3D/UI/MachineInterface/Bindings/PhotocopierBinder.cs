using System;
using System.Collections.Generic;
using SS3D.Systems.Bureaucracy;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// The photocopier's window. The department and form picked, and the search, are the viewer's own and never sent; Print
    /// sends the picked form's place on the list. A list's buttons are built once per department or search, not each refresh.
    /// </summary>
    public sealed class PhotocopierBinder : IMachineInterfaceBinder
    {
        /// <summary>Forms shown at once: more than any department has.</summary>
        private const int MaxShown = 11;

        private const string SelectedClass = "copier-choice--selected";

        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly Label _tonerText;
        private readonly Label _paperText;
        private readonly Label _trayText;
        private readonly Label _jobText;
        private readonly VisualElement _tonerFill;
        private readonly VisualElement _paperFill;
        private readonly NumericStepper _copies;
        private readonly SteelButton _copy;
        private readonly SteelButton _print;
        private readonly SteelButton _ejectOriginal;
        private readonly SteelButton _ejectToner;
        private readonly Label _picked;
        private readonly TextField _search;
        private readonly VisualElement _list;
        private readonly PanelTextEntry _textEntry;
        private readonly Dictionary<string, Button> _categories = new();
        private readonly List<(int Form, Button Button)> _shown = new();

        private PhotocopierInterfaceViewModel _model = new();
        private string _category = string.Empty;
        private int _form = -1;

        public PhotocopierBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement queryRoot = _shell?.ScreenContent ?? root;
            _identity = queryRoot.Q<DeviceIdentityBlock>("identity");
            _tonerText = queryRoot.Q<Label>("toner-value");
            _paperText = queryRoot.Q<Label>("paper-value");
            _trayText = queryRoot.Q<Label>("tray-value");
            _jobText = queryRoot.Q<Label>("job-value");
            _tonerFill = queryRoot.Q<VisualElement>("toner-fill");
            _paperFill = queryRoot.Q<VisualElement>("paper-fill");
            _copies = queryRoot.Q<NumericStepper>("copies");
            _copy = queryRoot.Q<SteelButton>("copy");
            _print = queryRoot.Q<SteelButton>("print");
            _ejectOriginal = queryRoot.Q<SteelButton>("eject-original");
            _ejectToner = queryRoot.Q<SteelButton>("eject-toner");
            _picked = queryRoot.Q<Label>("picked-form");
            _search = queryRoot.Q<TextField>("form-search");
            _list = queryRoot.Q<VisualElement>("form-list");
            _search.textEdition.placeholder = "Search the forms...";
            _textEntry = new PanelTextEntry(_search);

            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
            }

            _copies.DeltaRequested += StepCopies;
            _copies.ValueEntered += SetCopies;
            _copy.Clicked += () => Press(MachineInterfaceControlIds.Copier.Copy, 0);
            _print.Clicked += () => Press(MachineInterfaceControlIds.Copier.Print, _form);
            _ejectOriginal.Clicked += () => Press(MachineInterfaceControlIds.Copier.EjectOriginal, 0);
            _ejectToner.Clicked += () => Press(MachineInterfaceControlIds.Copier.EjectToner, 0);
            _search.RegisterValueChangedCallback(_ => ShowForms());
            _search.RegisterCallback<KeyDownEvent>(HandleSearchKey, TrickleDown.TrickleDown);
            BuildCategories(queryRoot.Q<VisualElement>("category-list"));
            ShowForms();
        }

        public event Action CloseRequested;

        // The window only sends actions.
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

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not PhotocopierInterfaceViewModel model)
            {
                return;
            }

            _model = model;
            if (_shell != null)
            {
                _shell.PowerOk = true;
            }

            if (_identity != null)
            {
                _identity.Subtitle = model.Subtitle;
            }

            _tonerText.text = model.HasToner ? $"{model.TonerPercent}%" : "No cartridge";
            _paperText.text = $"{model.Sheets} / {model.MaxSheets}";
            _trayText.text = model.HasOriginal ? model.Original : "Empty";
            _jobText.text = model.IsBusy ? $"{model.JobLeft} / {model.JobSize}" : "Empty";
            _tonerFill.style.width = Length.Percent(model.HasToner ? model.TonerPercent : 0);
            _paperFill.style.width = Length.Percent(model.MaxSheets > 0 ? Mathf.Min(100f, model.Sheets * 100f / model.MaxSheets) : 0f);
            _copies.ValueText = model.Copies.ToString();
            _copies.Locked = model.IsBusy;
            _ejectOriginal.Disabled = !model.HasOriginal;
            _ejectToner.Disabled = !model.HasToner || model.IsBusy;
            SetReady(_copy, model.HasOriginal && !model.IsBusy);
            ShowPicked();
        }

        public void Disconnect()
        {
            _textEntry.Release();
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }
        }

        private void BuildCategories(VisualElement holder)
        {
            foreach (BlankForm form in BlankForms.All)
            {
                string category = form.Category;
                if (_categories.ContainsKey(category))
                {
                    continue;
                }

                if (_category.Length == 0)
                {
                    _category = category;
                }

                Button button = new(() =>
                {
                    _category = category;
                    _search.SetValueWithoutNotify(string.Empty);
                    ShowForms();
                })
                {
                    text = category.Replace(" Department", string.Empty),
                };
                button.AddToClassList("copier-choice");
                button.AddToClassList("copier-category");
                button.AddToClassList("font-body");
                holder.Add(button);
                _categories[category] = button;
            }
        }

        // A search looks through every department.
        private void ShowForms()
        {
            string wanted = (_search.value ?? string.Empty).Trim();
            foreach (KeyValuePair<string, Button> category in _categories)
            {
                category.Value.EnableInClassList(SelectedClass, wanted.Length == 0 && category.Key == _category);
            }

            _list.Clear();
            _shown.Clear();
            for (int i = 0; i < BlankForms.All.Count && _shown.Count < MaxShown; i++)
            {
                BlankForm form = BlankForms.All[i];
                bool listed = wanted.Length == 0
                    ? form.Category == _category
                    : form.Name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0 || form.Code.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!listed)
                {
                    continue;
                }

                int index = i;
                Button button = new(() =>
                {
                    _form = index;
                    ShowPicked();
                })
                {
                    text = form.Name,
                };
                button.AddToClassList("copier-choice");
                button.AddToClassList("copier-form");
                button.AddToClassList("font-body");
                _list.Add(button);
                _shown.Add((index, button));
            }

            if (_shown.Count == 0)
            {
                Label none = new("No form by that name.");
                none.AddToClassList("copier-none");
                none.AddToClassList("font-body");
                _list.Add(none);
            }

            ShowPicked();
        }

        private void ShowPicked()
        {
            foreach ((int form, Button button) in _shown)
            {
                button.EnableInClassList(SelectedClass, form == _form);
            }

            _picked.text = BlankForms.TryGet(_form, out BlankForm picked) ? picked.Code : "Not selected";
            SetReady(_print, _form >= 0 && !_model.IsBusy);
        }

        // A blue button looks the same when it is disabled.
        private static void SetReady(SteelButton button, bool ready)
        {
            button.Disabled = !ready;
            button.Variant = ready ? SteelButtonVariant.Blue : SteelButtonVariant.Steel;
        }

        private void StepCopies(float delta) => SetCopies(Mathf.RoundToInt(Mathf.Clamp(_model.Copies + delta, 1, Photocopier.MaxCopies)));

        private void SetCopies(int copies) =>
            Press(MachineInterfaceControlIds.Copier.Copies, Mathf.Clamp(copies, 1, Photocopier.MaxCopies));

        private void Press(byte control, int value) => ActionControlChanged?.Invoke(control, value);

        private void HandleSearchKey(KeyDownEvent press)
        {
            if (press.keyCode is KeyCode.Return or KeyCode.KeypadEnter or KeyCode.Escape)
            {
                press.StopPropagation();
                _search.Blur();
            }
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();
    }
}
