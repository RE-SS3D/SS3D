using System;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>What the heater's and the ChemMaster's panels share: the shell, name and state, the vessel section and its button.</summary>
    public abstract class VesselMachineBinder : IMachineInterfaceBinder
    {
        public event Action CloseRequested;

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

        protected const string On = "is-on";

        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly GlanceableStatusChip _statusChip;
        private readonly SteelButton _takeOut;
        private readonly VesselPanelView _vessel;
        private readonly byte _takeOutControl;

        protected VesselMachineBinder(VisualElement root, byte takeOutControl)
        {
            _takeOutControl = takeOutControl;
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            Root = _shell?.ScreenContent ?? root;
            _identity = Root.Q<DeviceIdentityBlock>("identity");
            _statusChip = Root.Q<GlanceableStatusChip>("status-chip");
            _takeOut = Root.Q<SteelButton>("take-out-button");
            _vessel = new VesselPanelView(Root);
            if (_shell != null)
            {
                _shell.CloseClicked += HandleClose;
                _shell.UnpoweredText = "No power";
            }

            if (_takeOut != null)
            {
                _takeOut.Clicked += HandleTakeOut;
            }
        }

        protected VisualElement Root { get; }

        public abstract void Bind(IMachineInterfaceViewModel viewModel);

        public virtual void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleClose;
            }

            if (_takeOut != null)
            {
                _takeOut.Clicked -= HandleTakeOut;
            }
        }

        protected void BindFrame(string subtitle, StatusTone tone, string headline, string words, VesselPanelModel vessel)
        {
            if (_shell != null)
            {
                // Without power the whole screen goes dark instead (MachineInterfaceBehaviour.ScreenPowered).
                _shell.PowerOk = true;
            }

            if (_identity != null)
            {
                _identity.Subtitle = subtitle;
            }

            _statusChip?.SetContent(headline, string.Empty, tone, words);
            _vessel.Bind(vessel);
        }

        protected void Press(byte control, int value) => ActionControlChanged?.Invoke(control, value);

        /// <summary>A switch: a track with a thumb, lit while <c>is-on</c>. The panel's own state moves it, not the press.</summary>
        protected static VisualElement Switch(Action pressed)
        {
            var track = new VisualElement();
            track.AddToClassList("dispenser-switch");
            var thumb = new VisualElement { pickingMode = PickingMode.Ignore };
            thumb.AddToClassList("dispenser-switch__thumb");
            track.Add(thumb);
            track.RegisterCallback<ClickEvent>(_ => pressed());
            return track;
        }

        /// <summary>One choice in a segmented row.</summary>
        protected static VisualElement Segment(string text, Action pressed)
        {
            var item = new VisualElement();
            item.AddToClassList("dispenser-seg__item");
            item.Add(VesselPanelView.Text(text, "dispenser-seg__text"));
            item.RegisterCallback<ClickEvent>(_ => pressed());
            return item;
        }

        private void HandleClose() => CloseRequested?.Invoke();

        private void HandleTakeOut() => Press(_takeOutControl, 0);
    }
}
