using System;
using SS3D.Systems.Computers;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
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

        // A computer's screen grows with the game's window; a PDA's is always the same size (ComputerScreen.uss).
        private const float WidthShare = 0.68f;
        private const float HeightShare = 0.74f;
        private const float FrameWidth = 26f;
        private static readonly Vector2 SmallestScreen = new(762f, 562f);
        private static readonly Vector2 LargestScreen = new(1400f, 860f);

        private readonly VisualElement _root;
        private readonly DiegeticDeviceShell _shell;
        private readonly VisualElement _lamp = new();
        private string _lampClass;
        private bool _isComputer;

        public ComputerBinder(VisualElement root)
        {
            _root = root;
            _shell = root.Q<DiegeticDeviceShell>();
            _shell.CloseClicked += Close;
            _lamp.AddToClassList("pda-lamp-led");
            _shell.AddToHeader(_lamp);
            Screen = _shell.ScreenContent.Q<ComputerScreen>();
            Screen.ExitTapped += Close;
            root.RegisterCallback<GeometryChangedEvent>(HandleResized);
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
            _isComputer = device.Kind == ComputerKinds.Computer;
            Fit();
            _lamp.RemoveFromClassList(_lampClass);
            _lampClass = ComputerParts.LampClass(device.LightOn ? device.LightColour : null);
            _lamp.AddToClassList(_lampClass);
            Screen.Show(device);
        }

        public void Disconnect()
        {
            _shell.CloseClicked -= Close;
            Screen.ExitTapped -= Close;
            _root.UnregisterCallback<GeometryChangedEvent>(HandleResized);
        }

        private void HandleResized(GeometryChangedEvent evt) => Fit();

        private void Fit()
        {
            Rect window = _root.panel?.visualTree.layout ?? Rect.zero;
            if (!_isComputer || !(window.width > 0f && window.height > 0f))
            {
                return;
            }

            float width = Mathf.Round(Mathf.Clamp(window.width * WidthShare, SmallestScreen.x, LargestScreen.x));
            Screen.style.width = width;
            Screen.style.height = Mathf.Round(Mathf.Clamp(window.height * HeightShare, SmallestScreen.y, LargestScreen.y));
            _shell.style.width = width + FrameWidth;
        }

        private void Close() => CloseRequested?.Invoke();
    }
}
