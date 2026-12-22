using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    [UxmlElement]
    public partial class SmesPowerFlowRow : VisualElement
    {
        private const int ChevronCount = 3;
        private const int ChevronStepMs = 170;

        private readonly Label _inputGlyph;
        private readonly Label _outputGlyph;
        private int _lit;

        public SmesPowerFlowRow()
        {
            AddToClassList("smes-power-flow-row");

            Label stationGrid = CreateNode("Grid", "smes-power-flow-row__node--grid");
            _inputGlyph = CreateGlyph();
            Label smesNode = CreateNode("SMES", "smes-power-flow-row__node--core");
            smesNode.RemoveFromClassList("font-terminal");
            smesNode.AddToClassList("font-titling");
            _outputGlyph = CreateGlyph();
            Label distributionGrid = CreateNode("Distro", "smes-power-flow-row__node--distro");

            Add(stationGrid);
            Add(_inputGlyph);
            Add(smesNode);
            Add(_outputGlyph);
            Add(distributionGrid);

            schedule.Execute(StepChevrons).Every(ChevronStepMs);
        }

        public void SetFlow(bool inputActive, bool outputActive, StatusTone inputTone, StatusTone outputTone)
        {
            SetGlyph(_inputGlyph, inputActive, inputTone);
            SetGlyph(_outputGlyph, outputActive, outputTone);
        }

        // One chevron at a time is bright, moving the way the power does.
        private void StepChevrons()
        {
            _lit = (_lit + 1) % ChevronCount;
            Light(_inputGlyph);
            Light(_outputGlyph);
        }

        private void Light(Label glyph)
        {
            for (int i = 0; i < glyph.childCount; i++)
            {
                glyph[i].style.opacity = i == _lit ? 1f : 0.35f;
            }
        }

        private static Label CreateNode(string text, string modifier)
        {
            Label label = new(text);
            label.AddToClassList("smes-power-flow-row__node");
            label.AddToClassList(modifier);
            label.AddToClassList("font-terminal");
            return label;
        }

        private static Label CreateGlyph()
        {
            Label glyph = new("→");
            glyph.AddToClassList("smes-power-flow-row__glyph");
            glyph.AddToClassList("font-arcade");
            for (int i = 0; i < ChevronCount; i++)
            {
                VisualElement chevron = new() { pickingMode = PickingMode.Ignore };
                chevron.AddToClassList("smes-power-flow-row__chevron");
                glyph.Add(chevron);
            }

            return glyph;
        }

        private static void SetGlyph(Label glyph, bool active, StatusTone tone)
        {
            glyph.EnableInClassList("smes-power-flow-row__glyph--flowing", active);
            if (active)
            {
                glyph.text = string.Empty;
            }
            else if (tone == StatusTone.Danger)
            {
                glyph.text = "✕";
            }
            else
            {
                glyph.text = "·";
            }

            glyph.RemoveFromClassList("tone-success");
            glyph.RemoveFromClassList("tone-warning");
            glyph.RemoveFromClassList("tone-danger");
            glyph.RemoveFromClassList("tone-info");

            if (!active && tone == StatusTone.Danger)
            {
                glyph.AddToClassList("tone-danger");
            }
            else if (active)
            {
                string toneClass = tone switch
                {
                    StatusTone.Warning => "tone-warning",
                    StatusTone.Danger => "tone-danger",
                    _ => "tone-success",
                };
                glyph.AddToClassList(toneClass);
            }
            else
            {
                glyph.AddToClassList("tone-info");
            }
        }
    }
}
