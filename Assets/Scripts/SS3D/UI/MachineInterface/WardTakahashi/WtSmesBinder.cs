using System;
using SS3D.Systems.Tile.MapEditor.UI;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// Binds the Ward-Takahashi SMES terminal (WtSmesInterface.uxml). It sends the same controls as
    /// <see cref="Bindings.SmesUnitBinder"/>, so the machine doesn't know which screen is in front of it.
    /// </summary>
    public sealed class WtSmesBinder : IMachineInterfaceBinder
    {
        public event Action CloseRequested;

        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;

        private readonly DiegeticDeviceShell _shell;
        private readonly ConnectionStatusRow _connectionRow;
        private readonly WtSmesScreen _screen;

        public WtSmesBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>();
            VisualElement queryRoot = _shell?.ScreenContent ?? root;
            _connectionRow = queryRoot.Q<ConnectionStatusRow>("connection-row");
            _screen = queryRoot.Q<WtSmesScreen>("wt-screen");

            if (_shell != null)
            {
                _shell.UnpoweredText = "No power";
                _shell.CloseClicked += HandleCloseRequested;

                // The whole panel moves, not the shell: the host's open and close animation moves that.
                _shell.Q(className: "diegetic-device-shell__chassis-header")
                    .AddManipulator(new PanelDragManipulator(root, _ => true));
                if (_connectionRow != null)
                {
                    _shell.AddToHeader(_connectionRow);
                }
            }

            if (_screen == null)
            {
                return;
            }

            WtConsole console = _screen.Console;
            console.SwipeRequested += ReadId;
            console.LockRequested += ReadId;
            console.Input.Switched += on => BoolControlChanged?.Invoke(MachineInterfaceControlIds.Smes.Input, on);
            console.Output.Switched += on => BoolControlChanged?.Invoke(MachineInterfaceControlIds.Smes.Output, on);
            console.Input.LimitStepped += step => NumericControlChanged?.Invoke(MachineInterfaceControlIds.Smes.Input, step);
            console.Output.LimitStepped += step => NumericControlChanged?.Invoke(MachineInterfaceControlIds.Smes.Output, step);
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not SmesInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.ModelLabel = model.ModelLabel;
                _shell.PowerOk = model.ChassisPowerOk;
            }

            if (_connectionRow != null)
            {
                _connectionRow.StatusText = "Power net";
                _connectionRow.DotTone = model.ChassisPowerOk ? StatusTone.Success : StatusTone.Danger;
            }

            _screen?.Show(model);
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();

        private void ReadId() => ActionControlChanged?.Invoke(MachineInterfaceControlIds.Smes.ReadId, 0);
    }
}
