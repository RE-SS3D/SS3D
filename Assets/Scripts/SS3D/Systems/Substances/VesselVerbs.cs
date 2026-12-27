using SS3D.Interactions;
using SS3D.Interactions.Interfaces;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The verbs a held vessel offers on another or on itself (chemistry.md §3, §11): pour into, fill from, drink, open a sealed
    /// one, a dropper's draw, a tank's fill, and its amount, picked from the Amount list, stepped by the use key or the two pour amount keys. And that of a held
    /// thing that is dipped in it (<see cref="IDippable"/>). Each says when it applies. None for a container that isn't poured by hand (a mop).
    /// </summary>
    internal static class VesselVerbs
    {
        public static IInteraction[] For(SubstanceContainer container, InteractionEvent interactionEvent)
        {
            if (!container.PoursByHand)
            {
                return System.Array.Empty<IInteraction>();
            }

            int steps = container.TransferStepsMl.Count;
            bool isDippedIn = HeldVessel.TryGetHeld(interactionEvent, out IDippable dippable);
            var interactions = new IInteraction[9 + (steps > 1 ? steps : 0) + (isDippedIn ? 1 : 0)];
            interactions[0] = new PourIntoInteraction();
            interactions[1] = new FillFromInteraction();
            interactions[2] = new DrinkInteraction(container);
            interactions[3] = new OpenSealInteraction();
            interactions[4] = new StepPourAmountInteraction(0);
            interactions[5] = new KeyStepPourAmountInteraction(1);
            interactions[6] = new KeyStepPourAmountInteraction(-1);
            interactions[7] = new DrawUpInteraction();
            interactions[8] = new FillAtTankInteraction();
            for (int i = 0; i < steps && steps > 1; i++)
            {
                interactions[9 + i] = new SetPourAmountInteraction(i);
            }

            if (isDippedIn)
            {
                interactions[^1] = dippable.DipInto(container);
            }

            return interactions;
        }
    }
}
