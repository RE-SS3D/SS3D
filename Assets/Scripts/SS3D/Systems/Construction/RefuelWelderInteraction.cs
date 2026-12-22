using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Fills the held welder from a welding fuel tank (/tg/ <c>reagent_dispenser.dm</c>, the fuel tank's <c>welder_act</c>).
    /// Offered on a full welder and a lit one too: the first is told it's full, the second sets the tank off.
    /// </summary>
    public sealed class RefuelWelderInteraction : IToolInteraction
    {
        private readonly WeldingTool _welder;
        private readonly SubstanceContainer _tank;

        public RefuelWelderInteraction(WeldingTool welder, SubstanceContainer tank)
        {
            _welder = welder;
            _tank = tank;
        }

        public int Priority => 96;

        public string GetName(InteractionEvent interactionEvent) => "Refuel";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _welder != null && _tank != null && InteractionExtensions.RangeCheck(interactionEvent.WithTarget(_tank));

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _welder.ServerRefuel(_tank, InteractionNarration.ActorOf(interactionEvent));
            return false;
        }
    }
}
