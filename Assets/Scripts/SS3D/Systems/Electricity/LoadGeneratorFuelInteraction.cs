using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>Loads the held fuel sheets into a generator, as many as fit (/tg/ pacman <c>item_interaction</c>).</summary>
    public sealed class LoadGeneratorFuelInteraction : IInteraction, IClientInteractionSource
    {
        private readonly FuelPowerGenerator _generator;

        public LoadGeneratorFuelInteraction(FuelPowerGenerator generator)
        {
            _generator = generator;
        }

        /// <summary>Above its panel (60): with fuel in hand a click means loading it.</summary>
        public int Priority => 62;

        public string GetName(InteractionEvent interactionEvent) => "Load fuel";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _generator != null
            && _generator.TakesFuel(interactionEvent?.Source as Item)
            && PowerCellInteractionContext.ActorCanAct(interactionEvent)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _generator.ServerLoadFuel(interactionEvent.Source as Item);
            return false;
        }
    }
}
