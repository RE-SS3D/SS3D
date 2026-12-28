using System;
using SS3D.UI.MachineInterface.Components;
using SS3D.UI.Shell;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>What binding any Ward-Takahashi terminal shares: its device shell, and the controls it sends.</summary>
    public abstract class WtBinder<TScreen> : IMachineInterfaceBinder
        where TScreen : WtTerminal
    {
        public event Action CloseRequested;

        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;

        private readonly DiegeticDeviceShell _shell;
        private readonly ConnectionStatusRow _connectionRow;

        protected WtBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>();
            VisualElement queryRoot = _shell?.ScreenContent ?? root;
            _connectionRow = queryRoot.Q<ConnectionStatusRow>("connection-row");
            Screen = queryRoot.Q<TScreen>("wt-screen");
            if (_shell == null)
            {
                return;
            }

            _shell.CloseClicked += HandleCloseRequested;

            // The whole panel moves, not the shell: the host's open and close animation moves that.
            _shell.Q(className: "diegetic-device-shell__chassis-header")
                .AddManipulator(new PanelDragManipulator(root, _ => true));
            if (_connectionRow != null)
            {
                _shell.AddToHeader(_connectionRow);
            }
        }

        protected TScreen Screen { get; }

        public abstract void Bind(IMachineInterfaceViewModel viewModel);

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }
        }

        protected void ShowShell(string modelLabel, bool powerOk)
        {
            if (_shell != null)
            {
                _shell.ModelLabel = modelLabel;
                _shell.PowerOk = powerOk;
            }

            if (_connectionRow != null)
            {
                _connectionRow.StatusText = "Power net";
                _connectionRow.DotTone = powerOk ? StatusTone.Success : StatusTone.Danger;
            }
        }

        protected void SendBool(byte controlId, bool on) => BoolControlChanged?.Invoke(controlId, on);

        protected void SendNumeric(byte controlId, float delta) => NumericControlChanged?.Invoke(controlId, delta);

        protected void SendAction(byte controlId, int value) => ActionControlChanged?.Invoke(controlId, value);

        private void HandleCloseRequested() => CloseRequested?.Invoke();
    }
}
