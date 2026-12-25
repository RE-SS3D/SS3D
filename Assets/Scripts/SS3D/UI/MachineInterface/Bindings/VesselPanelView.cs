using System.Text;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>What a chemistry machine's vessel section draws.</summary>
    public sealed class VesselPanelModel
    {
        public bool Has { get; set; }

        public string Title { get; set; } = "Vessel";

        public DispenserReagentRow[] Contents { get; set; } = System.Array.Empty<DispenserReagentRow>();

        public float CapacityMl { get; set; }

        public float VolumeMl { get; set; }

        public string TemperatureWords { get; set; } = string.Empty;

        public bool Full { get; set; }

        /// <summary>What the empty slot asks for.</summary>
        public string EmptyWords { get; set; } = string.Empty;

        public static VesselPanelModel Of(VesselSnapshot vessel, string emptyWords) => new()
        {
            Has = vessel.Has,
            Title = vessel.Has ? ReagentDispenserInterfaceSnapshotMapper.Capitalised(string.IsNullOrEmpty(vessel.Name) ? "vessel" : vessel.Name) : "Vessel",
            Contents = vessel.Contents ?? System.Array.Empty<DispenserReagentRow>(),
            CapacityMl = vessel.CapacityMl,
            VolumeMl = vessel.VolumeMl,
            TemperatureWords = ReagentDispenserInterfaceSnapshotMapper.TemperatureLine(vessel.Kelvin),
            EmptyWords = emptyWords,
        };
    }

    /// <summary>
    /// The vessel section the chemistry machines share (UI bible "Reagent dispensers"): its volume as bands of each reagent's
    /// colour, what is in it and how warm it is; or an empty slot.
    /// </summary>
    public sealed class VesselPanelView
    {
        private readonly Label _vesselTitle;
        private readonly VisualElement _vesselFilled;
        private readonly VisualElement _vesselEmpty;
        private readonly Label _emptyHint;
        private readonly VisualElement _beakerGlass;
        private readonly Label _beakerTotal;
        private readonly Label _beakerUnit;
        private readonly VisualElement _contentRows;
        private readonly Label _temperature;
        private readonly VisualElement _fullTag;
        private string _contentSignature;

        public VesselPanelView(VisualElement q)
        {
            _vesselTitle = q.Q<Label>("vessel-title");
            _vesselFilled = q.Q<VisualElement>("vessel-filled");
            _vesselEmpty = q.Q<VisualElement>("vessel-empty");
            _emptyHint = q.Q<Label>("empty-hint");
            _beakerGlass = q.Q<VisualElement>("beaker-glass");
            _beakerTotal = q.Q<Label>("beaker-total");
            _beakerUnit = q.Q<Label>("beaker-unit");
            _contentRows = q.Q<VisualElement>("content-rows");
            _temperature = q.Q<Label>("temperature");
            _fullTag = q.Q<VisualElement>("full-tag");
        }

        public void Bind(VesselPanelModel model)
        {
            SetText(_vesselTitle, model.Title);
            Show(_vesselFilled, model.Has);
            Show(_vesselEmpty, !model.Has);
            SetText(_emptyHint, model.EmptyWords);
            if (!model.Has)
            {
                return;
            }

            SetText(_beakerTotal, ReagentDispenserInterfaceSnapshotMapper.Ml(model.VolumeMl));
            SetText(_beakerUnit, "/ " + ReagentDispenserInterfaceSnapshotMapper.Ml(model.CapacityMl) + " mL");
            SetText(_temperature, model.TemperatureWords);
            Show(_fullTag, model.Full);

            var signature = new StringBuilder().Append(model.CapacityMl).Append(':');
            foreach (DispenserReagentRow part in model.Contents)
            {
                signature.Append(part.Name).Append('=').Append(ReagentDispenserInterfaceSnapshotMapper.Ml(part.Ml)).Append(';');
            }

            // Nothing here is clickable, but rebuilding only on a change keeps the 5 Hz refresh cheap.
            if (signature.ToString() == _contentSignature)
            {
                return;
            }

            _contentSignature = signature.ToString();
            _beakerGlass?.Clear();
            _contentRows?.Clear();
            // Bottom up, the first part lowest; each band its share of the glass, never past its top in sum, since the
            // glass doesn't clip (machine-interface Pitfalls: overflow and rounding on one element draw white).
            float filled = 0f;
            for (int i = 0; i < model.Contents.Length && _beakerGlass != null; i++)
            {
                var band = new DataColourFill(model.Contents[i].Color);
                band.AddToClassList("dispenser-beaker__band");
                band.EnableInClassList("dispenser-beaker__band--bottom", i == 0);
                float share = model.CapacityMl > 0f ? Mathf.Clamp01(model.Contents[i].Ml / model.CapacityMl) * 100f : 0f;
                share = Mathf.Min(share, Mathf.Max(0f, 100f - filled));
                filled += share;
                band.style.height = Length.Percent(share);
                // The glass stacks from its bottom (justify flex-end), so each part goes above the last.
                _beakerGlass.Insert(0, band);
            }

            if (_contentRows == null)
            {
                return;
            }

            if (model.Contents.Length == 0)
            {
                var empty = new Label("Empty");
                empty.AddToClassList("dispenser-hint");
                _contentRows.Add(empty);
            }

            foreach (DispenserReagentRow part in model.Contents)
            {
                var row = new VisualElement();
                row.AddToClassList("dispenser-holds");
                row.Add(Swatch(part.Color));
                var name = new Label(part.Name);
                name.AddToClassList("dispenser-holds__name");
                row.Add(name);
                var amount = new Label(ReagentDispenserInterfaceSnapshotMapper.Ml(part.Ml) + " mL");
                amount.AddToClassList("dispenser-holds__n");
                row.Add(amount);
                _contentRows.Add(row);
            }
        }

        public static VisualElement Swatch(Color32 color)
        {
            var swatch = new DataColourFill(color);
            swatch.AddToClassList("dispenser-swatch");
            return swatch;
        }

        public static Label Text(string text, string style)
        {
            var label = new Label(text);
            label.AddToClassList(style);
            return label;
        }

        public static void SetText(Label label, string text)
        {
            if (label != null)
            {
                label.text = text;
            }
        }

        public static void Show(VisualElement element, bool shown)
        {
            if (element != null)
            {
                element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }
    }
}
