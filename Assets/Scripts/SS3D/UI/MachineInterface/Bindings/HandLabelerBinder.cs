using System;
using SS3D.Systems.Bureaucracy;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// The hand labeler's one line of text, focused as the window opens with the last text selected. Enter or the button sets
    /// it, and the window closes once the server took it; Escape closes the window and leaves the text as it was.
    /// </summary>
    public sealed class HandLabelerBinder : IMachineInterfaceBinder
    {
        private readonly DiegeticDeviceShell _shell;
        private readonly TextField _field;
        private readonly Label _left;
        private readonly Button _set;
        private readonly PanelTextEntry _textEntry;
        private Action<string> _sendText;
        private bool _filled;

        public HandLabelerBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement queryRoot = _shell?.ScreenContent ?? root;
            _field = queryRoot.Q<TextField>("label-text");
            _left = queryRoot.Q<Label>("labels-left");
            _set = queryRoot.Q<Button>("label-set");
            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
            }

            if (_set != null)
            {
                _set.clicked += Send;
            }

            if (_field == null)
            {
                return;
            }

            _field.maxLength = HandLabeler.MaxTextLength;
            _textEntry = new PanelTextEntry(_field);
            _field.RegisterCallback<KeyDownEvent>(HandleKey, TrickleDown.TrickleDown);
            _field.RegisterValueChangedCallback(_ => ShowSettable());
        }

        public event Action CloseRequested;

        // The text goes to the labeler itself: the window's controls carry only numbers.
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

        public event Action<byte, int> ActionControlChanged
        {
            add { }
            remove { }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not HandLabelerInterfaceViewModel model)
            {
                return;
            }

            _sendText = model.SendText;
            if (_shell != null)
            {
                _shell.PowerOk = true;
            }

            if (_left != null)
            {
                _left.text = model.LabelsLeft == 1 ? "1 label left" : $"{model.LabelsLeft} labels left";
            }

            // Later refreshes leave what is being typed alone.
            if (_filled || _field == null)
            {
                return;
            }

            _filled = true;
            _field.SetValueWithoutNotify(model.Text);
            ShowSettable();

            // Focus only takes once the field has been laid out.
            _field.schedule.Execute(() =>
            {
                _field.Focus();
                _field.SelectAll();
            });
        }

        public void Disconnect()
        {
            _textEntry?.Release();
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }
        }

        private void ShowSettable() => _set?.SetEnabled(HandLabeler.TryReadText(_field.value, out _));

        private void Send()
        {
            if (HandLabeler.TryReadText(_field.value, out string text))
            {
                _sendText?.Invoke(text);
            }
        }

        private void HandleKey(KeyDownEvent press)
        {
            if (press.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
            {
                press.StopPropagation();
                Send();
            }
            else if (press.keyCode == KeyCode.Escape)
            {
                press.StopPropagation();
                CloseRequested?.Invoke();
            }
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();
    }
}
