using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Where a pee or a poop is aimed (cleaning.md §2): into an open container clicked on, or at the spot on the floor that
    /// was clicked. Anything else, a wall, a body or an item that holds nothing, is no aim.
    /// </summary>
    internal readonly struct WasteAim
    {
        /// <summary>What it goes into; null for the floor.</summary>
        public readonly SubstanceContainer Into;

        /// <summary>Where it's aimed: the middle of the container's top, or the spot on the floor.</summary>
        public readonly Vector3 Point;

        private WasteAim(SubstanceContainer into, Vector3 point)
        {
            Into = into;
            Point = point;
        }

        public static bool TryResolve(InteractionEvent interactionEvent, out WasteAim aim)
        {
            aim = default;
            if (!interactionEvent.HasPoint)
            {
                return false;
            }

            if (interactionEvent.Target is IGameObjectProvider provider && provider.GameObject != null
                && OpenVessel.TryGet(provider.GameObject, out SubstanceContainer container))
            {
                aim = new WasteAim(container, MouthOf(container));
                return true;
            }

            if (FloorLiquidGround.IsFloorAt(interactionEvent.Point, interactionEvent.Normal))
            {
                aim = new WasteAim(null, interactionEvent.Point);
                return true;
            }

            return false;
        }

        // The middle of its top, by its solid colliders: where liquid goes in.
        private static Vector3 MouthOf(SubstanceContainer container)
        {
            bool any = false;
            Bounds bounds = default;
            foreach (Collider collider in container.GetComponentsInChildren<Collider>())
            {
                if (collider.isTrigger || !collider.enabled)
                {
                    continue;
                }

                if (!any)
                {
                    bounds = collider.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }

            return any ? new Vector3(bounds.center.x, bounds.max.y, bounds.center.z) : container.transform.position;
        }
    }
}
