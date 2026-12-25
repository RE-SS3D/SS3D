using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;
using Ids = SS3D.UI.MachineInterface.MachineInterfaceControlIds.Heater;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>The chemical heater's panel (UI bible "Chemical heater"): the temperature and its target on a scale, the switch, and what waits.</summary>
    public sealed class ChemicalHeaterBinder : VesselMachineBinder
    {
        private readonly Label _now;
        private readonly Label _nowWords;
        private readonly VisualElement _scale;
        private readonly VisualElement _fill;
        private readonly VisualElement _mark;
        private readonly Label _target;
        private readonly Label _hint;
        private readonly VisualElement _waiting;
        private readonly Label _waitsFor;
        private readonly Label _waitsFrom;
        private readonly VisualElement _fire;
        private readonly Label _fireText;
        private readonly VisualElement _switch;
        private bool _on;

        public ChemicalHeaterBinder(VisualElement root)
            : base(root, Ids.TakeOut)
        {
            _now = Root.Q<Label>("heat-now");
            _nowWords = Root.Q<Label>("heat-words");
            _scale = Root.Q<VisualElement>("heat-scale");
            _fill = Root.Q<VisualElement>("heat-fill");
            _mark = Root.Q<VisualElement>("heat-mark");
            _target = Root.Q<Label>("heat-target");
            _hint = Root.Q<Label>("heat-hint");
            _waiting = Root.Q<VisualElement>("waiting-section");
            _waitsFor = Root.Q<Label>("waits-for");
            _waitsFrom = Root.Q<Label>("waits-from");
            _fire = Root.Q<VisualElement>("fire-tag");
            _fireText = Root.Q<Label>("fire-text");
            Step("step-down-10", -10);
            Step("step-down-1", -1);
            Step("step-up-1", 1);
            Step("step-up-10", 10);
            _switch = Switch(() => Press(Ids.Switch, _on ? 0 : 1));
            Root.Q<VisualElement>("heat-switch")?.Add(_switch);
        }

        public override void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not ChemicalHeaterInterfaceViewModel model)
            {
                return;
            }

            BindFrame(model.Subtitle, model.StatusTone, model.StatusHeadline, model.StatusWords, model.Vessel);
            _on = model.On;
            _switch.EnableInClassList(On, model.On);
            VesselPanelView.SetText(_now, model.Now);
            VesselPanelView.SetText(_nowWords, model.NowWords);
            VesselPanelView.SetText(_target, model.Target);
            VesselPanelView.SetText(_hint, model.SwitchHint);
            _scale?.EnableInClassList("heater-scale--cold", model.Cold);
            if (_fill != null)
            {
                _fill.style.width = Length.Percent(model.NowFraction * 100f);
            }

            if (_mark != null)
            {
                _mark.style.left = Length.Percent(model.TargetFraction * 100f);
            }

            VesselPanelView.Show(_waiting, model.WaitsFor.Length > 0);
            VesselPanelView.SetText(_waitsFor, model.WaitsFor);
            VesselPanelView.SetText(_waitsFrom, model.WaitsFrom);
            VesselPanelView.Show(_fire, model.FireWords.Length > 0);
            VesselPanelView.SetText(_fireText, model.FireWords);
        }

        private void Step(string name, int degrees)
        {
            SteelButton button = Root.Q<SteelButton>(name);
            if (button != null)
            {
                button.Clicked += () => Press(Ids.Step, degrees);
            }
        }
    }
}
