using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// The window of a device: its frame, its header and the screen its content goes in. DiegeticDeviceShell.uss is all the look a
    /// new one needs; how to make one is in Documents/architecture/systems/machine-interface.md.
    /// </summary>
    [UxmlElement]
    public partial class DiegeticDeviceShell : VisualElement
    {
        public event Action CloseClicked;

        private readonly VisualElement _chassisHeader;
        private readonly VisualElement _powerGroup;
        private readonly Label _modelLabel;
        private readonly StatusDot _powerDot;
        private readonly Label _powerLabel;
        private readonly VisualElement _screen;
        private readonly ScrollView _scrollView;
        private readonly VisualElement _screenContent;
        private readonly Button _closeButton;
        private readonly Label _viewOnlyLabel;
        private readonly VisualElement _viewOnlyBlocker;
        private bool _powerOk = true;
        private bool _screenOff;
        private bool _readOnly;

        public DiegeticDeviceShell()
        {
            AddToClassList("diegetic-device-shell");

            VisualElement chassisHeader = _chassisHeader = new VisualElement();
            chassisHeader.AddToClassList("diegetic-device-shell__chassis-header");

            VisualElement modelGroup = new();
            modelGroup.AddToClassList("diegetic-device-shell__model-group");

            _modelLabel = new Label("DEVICE · FIELD UNIT");
            _modelLabel.AddToClassList("diegetic-device-shell__model-label");
            _modelLabel.AddToClassList("font-arcade");

            modelGroup.Add(_modelLabel);

            VisualElement powerGroup = _powerGroup = new VisualElement();
            powerGroup.AddToClassList("diegetic-device-shell__power-group");

            _powerDot = new StatusDot { Tone = StatusTone.Success };
            _powerLabel = new Label("PWR OK");
            _powerLabel.AddToClassList("diegetic-device-shell__power-label");
            _powerLabel.AddToClassList("font-arcade");

            powerGroup.Add(_powerDot);
            powerGroup.Add(_powerLabel);

            _closeButton = new Button(OnCloseClicked) { text = "×" };
            _closeButton.AddToClassList("diegetic-device-shell__close");

            _viewOnlyLabel = new Label("VIEW ONLY");
            _viewOnlyLabel.AddToClassList("diegetic-device-shell__power-label");
            _viewOnlyLabel.AddToClassList("diegetic-device-shell__view-only-label");
            _viewOnlyLabel.AddToClassList("font-arcade");
            _viewOnlyLabel.style.display = DisplayStyle.None;
            _viewOnlyLabel.style.marginRight = 8;

            chassisHeader.Add(modelGroup);
            chassisHeader.Add(_viewOnlyLabel);
            chassisHeader.Add(powerGroup);
            chassisHeader.Add(_closeButton);

            VisualElement bezel = new();
            bezel.AddToClassList("diegetic-device-shell__bezel");

            _screen = new VisualElement();
            _screen.AddToClassList("diegetic-device-shell__screen");
            _screen.name = "screen-surface";
            _screen.style.position = Position.Relative;
            _screen.style.flexGrow = 1;
            _screen.style.flexShrink = 1;
            _screen.style.minHeight = 0;

            _scrollView = new ScrollView(ScrollViewMode.Vertical);
            _scrollView.AddToClassList("diegetic-device-shell__scroll");
            _scrollView.name = "screen-scroll";
            _scrollView.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _scrollView.verticalScrollerVisibility = ScrollerVisibility.Auto;
            _scrollView.style.flexGrow = 1;
            _scrollView.style.flexShrink = 1;
            _scrollView.style.minHeight = 0;

            _screenContent = _scrollView.contentContainer;
            _screenContent.AddToClassList("diegetic-device-shell__screen-content");
            _screenContent.name = "screen-content";
            _screenContent.style.flexDirection = FlexDirection.Column;
            _screenContent.style.flexGrow = 0;
            _screenContent.style.flexShrink = 0;
            _screenContent.style.alignSelf = Align.Stretch;
            _screenContent.style.width = Length.Percent(100);

            _screen.Add(_scrollView);

            // Above the content: it hides it and takes the pointer, whatever a binder shows or enables underneath.
            VisualElement off = new() { name = "screen-off" };
            off.AddToClassList("diegetic-device-shell__off");
            VisualElement bolt = new();
            bolt.AddToClassList("diegetic-device-shell__off-bolt");
            bolt.generateVisualContent += DrawBolt;
            Label offLabel = new("NO POWER");
            offLabel.AddToClassList("diegetic-device-shell__off-label");
            offLabel.AddToClassList("font-arcade");
            off.Add(bolt);
            off.Add(offLabel);
            _screen.Add(off);

            // A ghost's screen (observer.md §3): over the content, it takes every click so nothing on the screen can be
            // pressed, and hands the wheel to the scroll view so the ghost can still read all of it.
            _viewOnlyBlocker = new VisualElement { name = "screen-view-only" };
            _viewOnlyBlocker.AddToClassList("diegetic-device-shell__view-only");
            _viewOnlyBlocker.style.position = Position.Absolute;
            _viewOnlyBlocker.style.left = 0;
            _viewOnlyBlocker.style.top = 0;
            _viewOnlyBlocker.style.right = 0;
            _viewOnlyBlocker.style.bottom = 0;
            _viewOnlyBlocker.style.display = DisplayStyle.None;
            _viewOnlyBlocker.RegisterCallback<WheelEvent>(OnViewOnlyWheel);
            _screen.Add(_viewOnlyBlocker);

            bezel.Add(_screen);

            hierarchy.Add(chassisHeader);
            hierarchy.Add(bezel);
        }

        public override VisualElement contentContainer => _screenContent;

        /// <summary>The strip with the model, the state and the close button; the window is dragged by it.</summary>
        public VisualElement Header => _chassisHeader;

        public VisualElement Screen => _screen;

        public ScrollView ScreenScroll => _scrollView;

        public VisualElement ScreenContent => _screenContent;

        [UxmlAttribute]
        public string ModelLabel
        {
            get => _modelLabel.text;
            set => _modelLabel.text = value;
        }

        [UxmlAttribute]
        public bool PowerOk
        {
            get => _powerOk;
            set
            {
                _powerOk = value;
                ShowPowerReadout();
            }
        }

        /// <summary>Puts <paramref name="element"/> in the chassis header, before the power readout and close button.</summary>
        public void AddToHeader(VisualElement element)
        {
            _chassisHeader.Insert(_chassisHeader.IndexOf(_powerGroup), element);
        }

        /// <summary>The device has no power: the screen is dark and nothing on it can be used. The close button still works.</summary>
        public bool ScreenOff
        {
            get => _screenOff;
            set
            {
                _screenOff = value;
                EnableInClassList("diegetic-device-shell--off", value);
                _scrollView.SetEnabled(!value);
                ShowPowerReadout();
            }
        }

        /// <summary>The screen is only to look at, for a ghost or beside someone using it: VIEW ONLY in the header, no control on it can be pressed. Close still works.</summary>
        public bool ReadOnly
        {
            get => _readOnly;
            set
            {
                _readOnly = value;
                EnableInClassList("diegetic-device-shell--read-only", value);
                _viewOnlyLabel.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                _viewOnlyBlocker.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void OnViewOnlyWheel(WheelEvent evt)
        {
            _scrollView.scrollOffset += new Vector2(0f, evt.delta.y * _scrollView.mouseWheelScrollSize);
            evt.StopPropagation();
        }

        private void ShowPowerReadout()
        {
            bool ok = _powerOk && !_screenOff;
            EnableInClassList("diegetic-device-shell--unpowered", !ok);
            _powerDot.Tone = ok ? StatusTone.Success : StatusTone.Danger;
            _powerLabel.text = ok ? "PWR OK" : "No power";
        }

        private static void DrawBolt(MeshGenerationContext context)
        {
            VisualElement element = context.visualElement;
            float width = element.contentRect.width;
            float height = element.contentRect.height;
            Painter2D painter = context.painter2D;
            painter.fillColor = element.resolvedStyle.color;
            painter.BeginPath();
            painter.MoveTo(new Vector2(width * 0.62f, 0f));
            painter.LineTo(new Vector2(width * 0.08f, height * 0.58f));
            painter.LineTo(new Vector2(width * 0.44f, height * 0.58f));
            painter.LineTo(new Vector2(width * 0.32f, height));
            painter.LineTo(new Vector2(width * 0.92f, height * 0.38f));
            painter.LineTo(new Vector2(width * 0.55f, height * 0.38f));
            painter.ClosePath();
            painter.Fill();
        }

        private void OnCloseClicked()
        {
            CloseClicked?.Invoke();
        }
    }
}
