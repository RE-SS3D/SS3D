using System.Collections.Generic;
using System.Text;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;
using Ids = SS3D.UI.MachineInterface.MachineInterfaceControlIds.ChemMaster;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// The ChemMaster's panel (UI bible "ChemMaster"): a switch for each reagent, pills or bottles and their size, and the run.
    /// Rows are rebuilt only when what they show changes, since a rebuilt control loses its click.
    /// </summary>
    public sealed class ChemMasterBinder : VesselMachineBinder
    {
        private readonly VisualElement _picks;
        private readonly VisualElement _pickSection;
        private readonly VisualElement _makeSection;
        private readonly VisualElement _runSection;
        private readonly VisualElement _kinds;
        private readonly VisualElement _sizes;
        private readonly Label _sum;
        private readonly Label _sumWords;
        private readonly SteelButton _make;
        private readonly SteelButton _stop;
        private readonly VisualElement _pips;
        private readonly VisualElement _runFill;
        private readonly List<VisualElement> _switches = new();
        private string _pickSignature;
        private string _sizeSignature;
        private int _pipCount = -1;

        public ChemMasterBinder(VisualElement root)
            : base(root, Ids.TakeOut)
        {
            _picks = Root.Q<VisualElement>("pick-rows");
            _pickSection = Root.Q<VisualElement>("pick-section");
            _makeSection = Root.Q<VisualElement>("make-section");
            _runSection = Root.Q<VisualElement>("run-section");
            _kinds = Root.Q<VisualElement>("kind-row");
            _sizes = Root.Q<VisualElement>("size-row");
            _sum = Root.Q<Label>("make-sum");
            _sumWords = Root.Q<Label>("make-words");
            _make = Root.Q<SteelButton>("make-button");
            _stop = Root.Q<SteelButton>("stop-button");
            _pips = Root.Q<VisualElement>("run-pips");
            _runFill = Root.Q<VisualElement>("run-fill");
            _kinds?.Add(Segment("Pills", () => Press(Ids.Bottles, 0)));
            _kinds?.Add(Segment("Bottles", () => Press(Ids.Bottles, 1)));
            if (_make != null)
            {
                _make.Clicked += HandleMake;
            }

            if (_stop != null)
            {
                _stop.Clicked += HandleStop;
            }
        }

        public override void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not ChemMasterInterfaceViewModel model)
            {
                return;
            }

            BindFrame(model.Subtitle, model.StatusTone, model.StatusHeadline, model.StatusWords, model.Vessel);
            VesselPanelView.Show(_pickSection, model.Vessel.Has);
            VesselPanelView.Show(_makeSection, model.Vessel.Has && !model.Making);
            VesselPanelView.Show(_make, model.Vessel.Has && !model.Making);
            VesselPanelView.Show(_runSection, model.Making);
            VesselPanelView.Show(_stop, model.Making);
            BindPicks(model);
            BindMake(model);
            BindRun(model);
        }

        public override void Disconnect()
        {
            if (_make != null)
            {
                _make.Clicked -= HandleMake;
            }

            if (_stop != null)
            {
                _stop.Clicked -= HandleStop;
            }

            base.Disconnect();
        }

        private void BindPicks(ChemMasterInterfaceViewModel model)
        {
            if (_picks == null)
            {
                return;
            }

            int count = System.Math.Min(model.Vessel.Contents.Length, model.Reagents.Length);
            var signature = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                signature.Append(model.Reagents[i]).Append('=').Append(ReagentDispenserInterfaceSnapshotMapper.Ml(model.Vessel.Contents[i].Ml)).Append(';');
            }

            if (signature.ToString() != _pickSignature)
            {
                _pickSignature = signature.ToString();
                _picks.Clear();
                _switches.Clear();
                for (int i = 0; i < count; i++)
                {
                    ushort reagent = model.Reagents[i];
                    DispenserReagentRow part = model.Vessel.Contents[i];
                    var row = new VisualElement();
                    row.AddToClassList("dispenser-holds");
                    row.Add(VesselPanelView.Swatch(part.Color));
                    row.Add(VesselPanelView.Text(part.Name, "dispenser-holds__name"));
                    row.Add(VesselPanelView.Text(ReagentDispenserInterfaceSnapshotMapper.Ml(part.Ml) + " mL", "dispenser-holds__n"));
                    VisualElement pick = Switch(() => Press(Ids.Pick, reagent));
                    pick.AddToClassList("dispenser-switch--row");
                    row.Add(pick);
                    _switches.Add(pick);
                    _picks.Add(row);
                }
            }

            for (int i = 0; i < _switches.Count && i < model.Picked.Length; i++)
            {
                _switches[i].EnableInClassList(On, model.Picked[i]);
            }

            _picks.SetEnabled(!model.Making);
        }

        private void BindMake(ChemMasterInterfaceViewModel model)
        {
            if (_kinds != null && _kinds.childCount == 2)
            {
                _kinds[0].EnableInClassList(On, !model.Bottles);
                _kinds[1].EnableInClassList(On, model.Bottles);
            }

            string signature = string.Join(",", model.SizesMl);
            if (_sizes != null && signature != _sizeSignature)
            {
                _sizeSignature = signature;
                _sizes.Clear();
                for (int i = 0; i < model.SizesMl.Count; i++)
                {
                    int size = i;
                    _sizes.Add(Segment(model.SizesMl[i].ToString(), () => Press(Ids.Size, size)));
                }
            }

            for (int i = 0; _sizes != null && i < _sizes.childCount; i++)
            {
                _sizes[i].EnableInClassList(On, i == model.SizeIndex);
            }

            VesselPanelView.SetText(_sum, model.Sum);
            VesselPanelView.SetText(_sumWords, model.SumWords);
            if (_make != null)
            {
                _make.Text = model.MakeText;
                _make.Disabled = !model.CanMake;
            }
        }

        private void BindRun(ChemMasterInterfaceViewModel model)
        {
            if (!model.Making || _pips == null)
            {
                return;
            }

            if (_pipCount != model.Planned)
            {
                _pipCount = model.Planned;
                _pips.Clear();
                for (int i = 0; i < model.Planned; i++)
                {
                    var pip = new VisualElement();
                    pip.AddToClassList("chemmaster-pip");
                    _pips.Add(pip);
                }
            }

            for (int i = 0; i < _pips.childCount; i++)
            {
                _pips[i].EnableInClassList(On, i < model.Made);
            }

            if (_runFill != null)
            {
                _runFill.style.width = Length.Percent(100f * model.Made / model.Planned);
            }
        }

        private void HandleMake() => Press(Ids.Make, 0);

        private void HandleStop() => Press(Ids.Stop, 0);
    }
}
