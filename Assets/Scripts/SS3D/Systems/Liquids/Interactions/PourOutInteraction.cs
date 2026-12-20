using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Pours the held container's amount onto the floor where the player clicked (cleaning.md §2; chemistry.md §3): as much as
    /// a pour into a cup would move, so filling, pouring and scooping all go by the one amount (owner, 2026-12-19: a shaker that
    /// filled by 250 mL emptied all at once). A bucket's amount is all of it. What is frozen stays. Only from an open, drainable one. Under Drop, so a plain click
    /// with a mug still puts the mug down.
    /// </summary>
    public sealed class PourOutInteraction : IInteraction
    {
        public string GetName(InteractionEvent interactionEvent) =>
            TryGetContainer(interactionEvent, out SubstanceContainer container) ? PourSteps.PourOutName(container.TransferAmountMl) : "Pour out";

        public string GetGenericName() => "PourOut";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            return interactionEvent.HasPoint
                   && interactionEvent.Source.GetRootSource() is Hand
                   && TryGetContainer(interactionEvent, out SubstanceContainer container)
                   && container.CanGiveOut && HoldsLiquid(container)
                   && InteractionExtensions.RangeCheck(interactionEvent, pointMustReach: true)
                   && FloorLiquidGround.IsFloorAt(interactionEvent.Point, interactionEvent.Normal);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (TryGetContainer(interactionEvent, out SubstanceContainer container)
                && SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                liquids.Moves.PourOut(interactionEvent.Point, container, Mathf.Min(container.LooseVolumeMl, container.TransferAmountMl));
            }

            return false;
        }

        private static bool TryGetContainer(InteractionEvent interactionEvent, out SubstanceContainer container)
        {
            container = null;
            return interactionEvent.Source is IGameObjectProvider held && held.GameObject.TryGetComponent(out container);
        }

        private static bool HoldsLiquid(SubstanceContainer container)
        {
            FloorLiquidKinds kinds = container.IsEmpty ? null : FloorLiquidKinds.Current;
            if (kinds == null)
            {
                return false;
            }

            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            foreach (MixtureEntry entry in container.Entries)
            {
                if (kinds.TryGetKind(entry.Reagent, out byte _) && MixtureOperations.IsLoose(registry, entry.Reagent, container.TemperatureKelvin))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
