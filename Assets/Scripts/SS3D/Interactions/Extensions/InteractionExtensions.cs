#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Interactions.Extensions
{
    public static class InteractionExtensions
    {
        /// <summary>
        /// Stops the reach cast this far short of each end, so the surface the point was resolved on,
        /// or a wall mount sitting flush on the near face of a wall, doesn't count as an obstruction.
        /// </summary>
        private const float ReachEndTolerance = 0.05f;

        private static readonly RaycastHit[] ReachHits = new RaycastHit[16];

        private static readonly List<Collider> NearestColliders = new();

        private static int _reachMask = -1;

        // Wall and door solids are on Default; the Walls layer only holds vision obstacles.
        private static int ReachMask => _reachMask == -1 ? _reachMask = LayerMask.GetMask("Default") : _reachMask;

        /// <summary>
        /// Resolves the interaction tier, defaulting to instant when not explicitly provided.
        /// </summary>
        public static InteractionTier GetInteractionTier(this IInteraction interaction, InteractionEvent interactionEvent)
        {
            if (interaction is IInteractionTierProvider tierProvider)
            {
                return tierProvider.GetTier(interactionEvent);
            }

            return InteractionTier.Instant;
        }

        /// <summary>
        /// Check if position of player changed, if it did by a distance above tolerance, should return false;
        /// </summary>>
        public static bool CharacterMoveCheck(Vector3 startingPosition, Vector3 currentPosition, float tolerance = 0.1f)
        {
            return Vector3.Distance(startingPosition, currentPosition) < tolerance;
        }


        /// <summary>
        /// Whether the interaction's point (or its target, when it has none) is within the source's reach, measured from the
        /// source's <see cref="IInteractionOriginProvider.ReachOrigin"/> (a hand's shoulder) and not through a reach blocker.
        /// Every hand verb shares the one reach; none has its own. A verb that acts at the point itself, not on the target
        /// (pouring onto the floor), passes <paramref name="pointMustReach"/>, so a point out of reach fails instead of falling
        /// back to the target: a client could otherwise send any point on a floor it can touch.
        /// </summary>
        public static bool RangeCheck(InteractionEvent interactionEvent, bool pointMustReach = false)
        {
            IInteractionRangeLimit interactionRangeLimit = interactionEvent.Source.GetComponentInTree<IInteractionRangeLimit>(out IGameObjectProvider provider);
            if (interactionRangeLimit == null)
            {
                // No range limit
                return true;
            }

            // Block interaction when point is on top of wall or above.
            if (interactionEvent.HasPoint && IsWallTop(interactionEvent.Point, 0.1f))
            {
                return false;
            }

            Vector3 sourcePosition;
            if (provider is IInteractionOriginProvider origin)
            {
                // Object reaches from a point of its own (a hand, from its shoulder)
                sourcePosition = origin.ReachOrigin;
            }
            else
            {
                // Use default game object origin
                sourcePosition = provider.GameObject.transform.position;
            }

            RangeLimit range = interactionEvent.Source.GetRange();

            // On the server, a moving client's body is drawn behind where it was when it asked: try again from there.
            return RangeLimit.InReach(sourcePosition, provider as IInteractionReachLead,
                from => IsReachableFrom(from, range, interactionEvent, pointMustReach));
        }

        private static bool IsReachableFrom(Vector3 sourcePosition, RangeLimit range, InteractionEvent interactionEvent, bool pointMustReach)
        {
            if (interactionEvent.HasPoint && range.IsInRange(sourcePosition, interactionEvent.Point))
            {
                return IsReachUnobstructed(sourcePosition, interactionEvent.Point, interactionEvent.Target);
            }

            if (pointMustReach)
            {
                return false;
            }

            // Missing or out-of-range points still range against the target itself.
            // Never treat an unresolved point as unlimited range — wall mounts without
            // colliders otherwise pass RangeCheck from anywhere.
            return IsTargetWithinRange(sourcePosition, range, interactionEvent.Target, out Vector3 reachPoint)
                && IsReachUnobstructed(sourcePosition, reachPoint, interactionEvent.Target);
        }

        /// <summary>
        /// True when no <see cref="IReachBlocker"/> (wall, window, closed door) other than the target
        /// itself sits between <paramref name="origin"/> and <paramref name="reachPoint"/>. Casts both
        /// ways, because a ray that starts inside a collider does not hit that collider.
        /// </summary>
        public static bool IsReachUnobstructed(Vector3 origin, Vector3 reachPoint, IInteractionTarget target)
        {
            Transform targetRoot = GetTargetTransform(target);
            if (targetRoot != null)
            {
                // Shut away (a body under the stasis bed's cover): no one's hand gets to it, from any side or angle.
                if (targetRoot.GetComponentInParent<IOutOfReach>() is { OutOfReach: true })
                {
                    return false;
                }

                IReachSurface surface = targetRoot.GetComponentInParent<IReachSurface>();
                if (surface != null)
                {
                    reachPoint = surface.GetReachPoint(reachPoint);
                }
            }

            Vector3 delta = reachPoint - origin;
            float distance = delta.magnitude;
            if (distance <= ReachEndTolerance)
            {
                return true;
            }

            Vector3 direction = delta / distance;
            float castLength = distance - ReachEndTolerance;

            return !HasBlockingHit(origin, direction, castLength, targetRoot)
                && !HasBlockingHit(reachPoint, -direction, castLength, targetRoot);
        }

        /// <summary>
        /// The target's transform. Not every target is an <see cref="IGameObjectProvider"/> (airlocks,
        /// lockers), so <see cref="InteractionTargetExtensions.GetGameObject"/> alone can't exempt them.
        /// </summary>
        private static Transform GetTargetTransform(IInteractionTarget target)
        {
            GameObject targetObject = target?.GetGameObject();
            if (targetObject != null)
            {
                return targetObject.transform;
            }

            return target is Component component && component != null ? component.transform : null;
        }

        private static bool HasBlockingHit(Vector3 origin, Vector3 direction, float length, Transform targetRoot)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, ReachHits, length, ReachMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hitCollider = ReachHits[i].collider;
                if (hitCollider == null)
                {
                    continue;
                }

                if (targetRoot != null && hitCollider.transform.IsChildOf(targetRoot))
                {
                    continue;
                }

                IReachBlocker blocker = hitCollider.GetComponentInParent<IReachBlocker>();
                if (blocker == null || !blocker.BlocksReach)
                {
                    continue;
                }

                // The target is part of the blocker (an airlock's own panel, a wall's interaction child).
                if (targetRoot != null && blocker is Component blockerComponent && targetRoot.IsChildOf(blockerComponent.transform))
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// The point of <paramref name="target"/> nearest <paramref name="origin"/>, which a reach is measured to: on the bounds
        /// of its nearest enabled solid collider, or of its nearest enabled trigger when it has no solid one, or its pivot when
        /// it has neither. A range check without a point and <c>Hand.CanInteract</c> both measure to it, so the two agree on
        /// any target, a tile-wide one reached at its near face.
        /// </summary>
        public static Vector3 NearestReachPoint(GameObject target, Vector3 origin)
        {
            Vector3 nearestSolid = target.transform.position;
            Vector3 nearestTrigger = nearestSolid;
            float solidSqrDistance = float.MaxValue;
            float triggerSqrDistance = float.MaxValue;
            bool hasSolid = false;
            bool hasTrigger = false;

            target.GetComponentsInChildren(false, NearestColliders);
            foreach (Collider candidate in NearestColliders)
            {
                if (!candidate.enabled)
                {
                    continue;
                }

                Vector3 point = candidate.ClosestPointOnBounds(origin);
                float sqrDistance = (point - origin).sqrMagnitude;
                if (candidate.isTrigger)
                {
                    if (sqrDistance < triggerSqrDistance)
                    {
                        triggerSqrDistance = sqrDistance;
                        nearestTrigger = point;
                        hasTrigger = true;
                    }
                }
                else if (sqrDistance < solidSqrDistance)
                {
                    solidSqrDistance = sqrDistance;
                    nearestSolid = point;
                    hasSolid = true;
                }
            }

            NearestColliders.Clear();
            return hasTrigger && !hasSolid ? nearestTrigger : nearestSolid;
        }

        private static bool IsTargetWithinRange(Vector3 sourcePosition, RangeLimit range, IInteractionTarget target, out Vector3 reachPoint)
        {
            reachPoint = sourcePosition;
            if (target == null)
            {
                return false;
            }

            GameObject targetObject = target.GetGameObject();
            if (targetObject == null)
            {
                return false;
            }

            reachPoint = NearestReachPoint(targetObject, sourcePosition);
            return range.IsInRange(sourcePosition, reachPoint);
        }

        private static bool IsWallTop(Vector3 position, float deadzone = 0)
        {
            return false;
            /*
            TileObject tileObject = TileManager.singleton.GetTile(position);
            if (!tileObject.Tile.turf.isWall)
            {
                return false;
            }

            GameObject wallGameObject = tileObject.GetLayer(1);
            Collider[] collidersOnWall = wallGameObject.GetComponentsInChildren<Collider>();
            float topHeight = 0;
            for (int i = 0; i < collidersOnWall.Length; i++)
            {
                topHeight = Mathf.Max(topHeight, collidersOnWall[i].bounds.max.y);
            }

            return position.y >= topHeight - deadzone;
            */
        }
    }
}
