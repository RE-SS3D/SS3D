using System;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>One side of the machine, input or output: what flows, which way, its level, its switch and its target.</summary>
    public sealed class WtPort : WtFrame
    {
        public event Action<bool> Switched;

        public event Action<float> LimitStepped;

        private const float StepKw = 10f;

        private readonly WtReading _current = new("kW");
        private readonly WtFlow _flow;
        private readonly WtGlowText _state = new("wt-port__state");
        private readonly WtSegmentBar _bar = new();
        private readonly Button _switch;
        private readonly Label _switchText;
        private readonly WtLiveNumber _limit = new("wt-port__limit");
        private bool _on;

        public WtPort(string icon, string title, WtFlow flow)
            : base("wt-frame--port", icon, title)
        {
            _flow = flow;
            VisualElement live = WtParts.Box("wt-port__live");
            live.Add(_current);
            live.Add(_flow);
            live.Add(_state);
            Add(live);

            _bar.AddToClassList(WtParts.LineClass);
            Add(_bar);

            (_switch, _switchText) = WtParts.IconButton("power", string.Empty, "wt-port__switch", () => Switched?.Invoke(!_on));
            VisualElement target = WtParts.Box("wt-port__target", WtParts.LineClass);
            target.Add(WtParts.Icon("target"));
            target.Add(WtParts.Text("TARGET"));

            VisualElement controls = WtParts.Box("wt-port__controls");
            controls.Add(_switch);
            controls.Add(target);
            controls.Add(Stepper("-", -StepKw));
            controls.Add(_limit);
            controls.Add(Stepper("+", StepKw));
            Add(controls);
        }

        public void Set(bool on, bool live, string state, float currentKw, float limitKw, StatusTone tone)
        {
            _on = on;
            _current.Set($"{currentKw:0.0}", tone);
            _flow.Set(live, tone);
            _state.Text = state;
            WtParts.ApplyTone(_state, tone);
            _state.EnableInClassList("wt-port__state--off", !on);
            _bar.Set(limitKw > 0f ? currentKw / limitKw : 0f, tone);
            _switchText.text = on ? "ON" : "OFF";
            _switch.EnableInClassList("wt-port__switch--on", on);
            _limit.Set($"{limitKw:0} kW");
        }

        private Button Stepper(string text, float step)
        {
            Button button = new(() => LimitStepped?.Invoke(step)) { text = text };
            button.AddToClassList("wt-button");
            button.AddToClassList("wt-port__step");
            button.AddToClassList(WtParts.LineClass);
            return button;
        }
    }
}
