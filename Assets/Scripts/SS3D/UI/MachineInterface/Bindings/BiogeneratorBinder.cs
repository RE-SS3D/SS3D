using System.Collections.Generic;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;
using Ids = SS3D.UI.MachineInterface.MachineInterfaceControlIds.Biogenerator;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>The biogenerator's panel: what it makes as the dispensers' taps, the pour amounts, the biomass and the hopper.</summary>
    public sealed class BiogeneratorBinder : VesselMachineBinder
    {
        private readonly VisualElement _grid;
        private readonly VisualElement _amounts;
        private readonly Label _biomass;
        private readonly VisualElement _hopperFill;
        private readonly Label _hopperWords;
        private readonly List<VisualElement> _tiles = new();
        private readonly List<VisualElement> _segments = new();
        private string _amountSignature;

        public BiogeneratorBinder(VisualElement root)
            : base(root, Ids.TakeOut)
        {
            _grid = Root.Q<VisualElement>("product-grid");
            _amounts = Root.Q<VisualElement>("amount-row");
            _biomass = Root.Q<Label>("biomass");
            _hopperFill = Root.Q<VisualElement>("hopper-fill");
            _hopperWords = Root.Q<Label>("hopper-words");
        }

        public override void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not BiogeneratorInterfaceViewModel model)
            {
                return;
            }

            BindFrame(model.Subtitle, model.StatusTone, model.StatusHeadline, model.StatusWords, model.Vessel);
            VesselPanelView.SetText(_biomass, model.Biomass);
            VesselPanelView.SetText(_hopperWords, model.HopperWords);
            if (_hopperFill != null)
            {
                _hopperFill.style.width = Length.Percent(model.HopperFraction * 100f);
            }

            BindProducts(model);
            BindAmounts(model);
        }

        private void BindProducts(BiogeneratorInterfaceViewModel model)
        {
            if (_grid == null)
            {
                return;
            }

            // Its products never change, so the tiles are made once.
            for (int i = _tiles.Count; i < model.Products.Length; i++)
            {
                int product = i;
                var tile = new VisualElement { name = "product-" + i };
                tile.AddToClassList("dispenser-tile");
                var edge = new DataColourFill(model.Products[i].Color);
                edge.AddToClassList("dispenser-tile__edge");
                tile.Add(edge);
                tile.Add(VesselPanelView.Swatch(model.Products[i].Color));
                tile.Add(VesselPanelView.Text(model.Products[i].Name, "dispenser-tile__name"));
                tile.RegisterCallback<ClickEvent>(_ => Press(Ids.Pour, product));
                _tiles.Add(tile);
                _grid.Add(tile);
            }

            for (int i = 0; i < _tiles.Count && i < model.CanPour.Length; i++)
            {
                _tiles[i].SetEnabled(model.CanPour[i]);
                _tiles[i].EnableInClassList(On, i == model.LitProduct);
            }
        }

        private void BindAmounts(BiogeneratorInterfaceViewModel model)
        {
            if (_amounts == null)
            {
                return;
            }

            // With no vessel the last one's amounts stay, greyed, as the dispensers' do.
            string signature = string.Join(",", model.StepsMl);
            if (model.StepsMl.Length > 0 && signature != _amountSignature)
            {
                _amountSignature = signature;
                _amounts.Clear();
                _segments.Clear();
                for (int i = 0; i < model.StepsMl.Length; i++)
                {
                    int step = i;
                    VisualElement segment = Segment(model.StepsMl[i].ToString(), () => Press(Ids.Amount, step));
                    _segments.Add(segment);
                    _amounts.Add(segment);
                }
            }

            for (int i = 0; i < _segments.Count; i++)
            {
                _segments[i].EnableInClassList(On, i == model.StepIndex);
            }

            VesselPanelView.Show(_amounts, _segments.Count > 0);
            _amounts.SetEnabled(model.Vessel.Has);
        }
    }
}
