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
    /// Empties the held container onto the floor where the player clicked (cleaning.md §2): everything in it at once, as a
    /// splash does in /tg/. Under Drop, so a plain click with a mug still puts the mug down.
    /// </summary>
    public sealed class PourOutInteraction : IInteraction
    {
        public string GetName(InteractionEvent interactionEvent) => "Pour out";

        public string GetGenericName() => "PourOut";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            return interactionEvent.HasPoint
                   && interactionEvent.Source.GetRootSource() is Hand
                   && TryGetContainer(interactionEvent, out SubstanceContainer container)
                   && !container.Locked && HoldsLiquid(container)
                   && InteractionExtensions.RangeCheck(interactionEvent, pointMustReach: true)
                   && FloorLiquidGround.IsFloorAt(interactionEvent.Point, interactionEvent.Normal);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (TryGetContainer(interactionEvent, out SubstanceContainer container)
                && SubSystems.TryGet(out FloorLiquidSubSystem liquids)
                && liquids.ServerPour(interactionEvent.Point, container.Entries, container.TemperatureKelvin))
            {
                container.Empty();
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

            foreach (MixtureEntry entry in container.Entries)
            {
                if (kinds.TryGetKind(entry.Reagent, out byte _))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
