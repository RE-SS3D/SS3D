using SS3D.Core;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Rounds;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// The evacuation's countdown in the alert stack (round-end.md §3): until the shuttle docks, until it leaves, and until
    /// it reaches CentCom. The round's, not the body's, so it isn't in <see cref="AlertStackState"/>.
    /// </summary>
    public sealed class EvacChip : VisualElement
    {
        public const string ElementName = "alert-evac";

        private const long RefreshMs = 200;

        private readonly Label _label;

        public EvacChip()
        {
            name = ElementName;
            pickingMode = PickingMode.Ignore;
            AddToClassList("alert-chip");
            AddToClassList("alert-chip--evac");
            AddToClassList("alert-chip--labelled");

            VisualElement box = new() { pickingMode = PickingMode.Ignore };
            box.AddToClassList("alert-chip__box");
            VisualElement glyph = new() { pickingMode = PickingMode.Ignore };
            glyph.AddToClassList("alert-chip__glyph");
            box.Add(glyph);
            Add(box);

            _label = new Label { pickingMode = PickingMode.Ignore };
            _label.AddToClassList("alert-chip__label");
            _label.AddToClassList("font-arcade");
            Add(_label);

            Show(EvacPhase.Idle, 0);
            // The subsystem comes and goes with the session, and the HUD outlives it.
            schedule.Execute(Refresh).Every(RefreshMs);
        }

        public void Show(EvacPhase phase, int seconds)
        {
            string text = Text(phase, seconds);
            style.display = text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _label.text = text;
            EnableInClassList("alert-chip--critical", phase == EvacPhase.Docked);
        }

        public static string Text(EvacPhase phase, int seconds) => phase switch
        {
            EvacPhase.Called => "Shuttle in " + EvacText.Clock(seconds),
            EvacPhase.Docked => "Leaves in " + EvacText.Clock(seconds),
            EvacPhase.InTransit => "CentCom in " + EvacText.Clock(seconds),
            _ => string.Empty,
        };

        /// <summary>The countdown stands still once something else ends the round, so it goes.</summary>
        private void Refresh()
        {
            if (SubSystems.TryGet(out EvacuationSubSystem evacuation) && evacuation.IsClientInitialized
                && SubSystems.TryGet(out RoundSubSystem rounds) && rounds.CurrentRoundState == RoundState.Ongoing)
                Show(evacuation.Phase, evacuation.SecondsLeft);
            else
                Show(EvacPhase.Idle, 0);
        }
    }
}
