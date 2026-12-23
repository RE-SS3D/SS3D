#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using SS3D.Attributes;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The physics side of R5: whether static station geometry lies within <see cref="ZeroGravityRules.ReachRadius"/> of
    /// a floating body. Walls, windows, grilles, airlocks, girders, lattices and the floor's edge count; lockers, items
    /// and bodies don't (<see cref="ZeroGravityRules.CountsAsReach"/>). Owner-side: a pure client whose tiles haven't
    /// arrived finds no colliders and so no reach, never a false one (Decision 21).
    /// </summary>
    public static class ZeroGravityReach
    {
        [RoundScoped]
        private static readonly Collider[] Hits = new Collider[16];

        private static int _mask = -1;

        /// <summary>Tile colliders live on these layers (Decision 46).</summary>
        public static int Mask => _mask != -1 ? _mask : _mask = LayerMask.GetMask("Default", "Walls");

        /// <summary>From the middle of <paramref name="body"/>, as its controller stands.</summary>
        public static bool IsStructureInReach(Transform body, CharacterController controller) =>
            IsStructureInReach(body.position + Vector3.up * (controller != null ? controller.height * 0.5f : 0.9f));

        public static bool IsStructureInReach(Vector3 centre)
        {
            int count = Physics.OverlapSphereNonAlloc(centre, ZeroGravityRules.ReachRadius, Hits, Mask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (CountsAsReach(Hits[i]))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool CountsAsReach(Collider hit) => ZeroGravityRules.CountsAsReach(
            hit.GetComponentInParent<PlacedTileObject>() != null,
            hit.GetComponentInParent<Draggable>() != null,
            hit.GetComponentInParent<Item>() != null,
            hit.GetComponentInParent<Entity>() != null);

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Hits, 0, Hits.Length);
            return 0;
        }
    }
}
