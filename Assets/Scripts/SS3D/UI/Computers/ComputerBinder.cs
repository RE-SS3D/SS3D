using System;
using SS3D.Systems.Computers;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Components;
using SS3D.UI.Shell;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>Puts a device's screen in the machines' window, in the SMES's frame: its header shows the name, a PDA's light and the power.</summary>
    public sealed class ComputerBinder : IMachineInterfaceBinder
    {
        public event Action CloseRequested;

        // The screen asks its device through IComputerBridge instead: these can't name an app or carry text.
#pragma warning disable CS0067
        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;
#pragma warning restore CS0067

        private readonly DiegeticDeviceShell _shell;
        private readonly VisualElement _lamp = new();
        private string _lampClass;

        public ComputerBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>();
            _shell.UnpoweredText = "No power";
            _shell.CloseClicked += Close;
            _shell.Q(className: "diegetic-device-shell__chassis-header")
                .AddManipulator(new PanelDragManipulator(root, _ => true));
            _lamp.AddToClassList("pda-lamp-led");
            _shell.AddToHeader(_lamp);
            Screen = _shell.ScreenContent.Q<ComputerScreen>();
            Screen.ExitTapped += Close;
        }

        public ComputerScreen Screen { get; }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not ComputerViewModel { Device: var device })
            {
                return;
            }

            _shell.ModelLabel = device.DeviceName;
            _shell.EnableInClassList("diegetic-device-shell--desktop", device.Kind == ComputerKinds.Computer);
            _lamp.RemoveFromClassList(_lampClass);
            _lampClass = ComputerParts.LampClass(device.LightOn ? device.LightColour : null);
            _lamp.AddToClassList(_lampClass);
            Screen.Show(device);
        }

        public void Disconnect()
        {
            _shell.CloseClicked -= Close;
            Screen.ExitTapped -= Close;
        }

        private void Close() => CloseRequested?.Invoke();
    }
}
