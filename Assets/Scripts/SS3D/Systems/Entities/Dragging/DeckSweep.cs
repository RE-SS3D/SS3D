using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// The box around a piece of furniture's solid colliders, cast along a move on the deck so the move stops 2 cm short
    /// of a wall, a window or a closed door leaf (<see cref="DragRules.SweptStep"/>). Bodies and items (other layers) and
    /// the furniture's own colliders don't stop it, and a box that starts overlapping something (a chair its sitter rolled
    /// into a table) may move out of it or along it, never further in. A drag on a rope (<see cref="RopeDrag"/>) and a
    /// shove's slide (<c>FurnitureShove</c>) move furniture through it.
    /// </summary>
    public sealed class DeckSweep
    {
        private const float FloorClearance = 0.06f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static int Mask = -1;

        /// <summary>The solid colliders' box relative to the transform, captured while the object was at rest.</summary>
        private Vector3 _centreOffset;
        private Vector3 _extents;

        public bool HasBox { get; private set; }

        /// <summary>
        /// Takes the box from <paramref name="target"/>'s solid colliders. Call it with the object at rest, so those
        /// colliders' bounds are in step with its transform.
        /// </summary>
        public void Capture(Transform target)
        {
            HasBox = TryGetSolidBounds(target, out Bounds solid);
            if (HasBox)
            {
                _centreOffset = solid.center - target.position;
                _extents = solid.extents;
            }
        }

        public void Clear() => HasBox = false;

        /// <summary>How far the box reaches from the pivot toward <paramref name="toward"/> on the deck (<see cref="DragRules.BoxReach"/>); 0 without one.</summary>
        public float Reach(Vector3 toward) => HasBox ? DragRules.BoxReach(_centreOffset, _extents, toward) : 0f;

        /// <summary>Moves <paramref name="target"/> by <paramref name="delta"/>, stopping short of the first hit; true when it hit.</summary>
        public bool Move(Transform target, Vector3 delta)
        {
            bool hit = TrySweep(target, delta, out float hitDistance);
            target.position += DragRules.SweptStep(delta, hit, hitDistance);
            return hit;
        }

        /// <summary>
        /// Moves <paramref name="target"/> by <paramref name="delta"/> like <see cref="Move"/>, then slides what a hit left of the
        /// move along the surface it hit (<see cref="DragRules.SlideRemainder"/>, one more sweep); true when it hit.
        /// </summary>
        public bool Slide(Transform target, Vector3 delta)
        {
            bool hit = TrySweep(target, delta, out float hitDistance, out Vector3 hitNormal);
            Vector3 moved = DragRules.SweptStep(delta, hit, hitDistance);
            target.position += moved;
            if (!hit)
            {
                return false;
            }

            Vector3 rest = DragRules.SlideRemainder(delta, moved, hitNormal);
            if (rest != Vector3.zero)
            {
                bool again = TrySweep(target, rest, out hitDistance, out _);
                target.position += DragRules.SweptStep(rest, again, hitDistance);
            }

            return true;
        }

        /// <summary>
        /// Casts the box along <paramref name="delta"/>, lifted and trimmed off the floor it stands on. False with no box
        /// (nothing solid to sweep) or nothing in the way.
        /// </summary>
        public bool TrySweep(Transform target, Vector3 delta, out float hitDistance) => TrySweep(target, delta, out hitDistance, out _);

        /// <summary><see cref="TrySweep(Transform, Vector3, out float)"/>, with the normal of the surface it hit first.</summary>
        public bool TrySweep(Transform target, Vector3 delta, out float hitDistance, out Vector3 hitNormal)
        {
            hitDistance = 0f;
            hitNormal = Vector3.zero;
            float distance = delta.magnitude;
            if (!HasBox || distance <= 0f)
            {
                return false;
            }

            // From the transform, not the colliders' bounds: with auto sync transforms off, a collider only catches up
            // with this Update-rate move at the next physics step, so its bounds can already sit inside the wall, where a
            // cast has no distance to stop at (owner hand test 2026-11-20: a locker walked through a wall).
            Bounds bounds = new(target.position + _centreOffset, _extents * 2f);

            if (Mask == -1)
            {
                Mask = LayerMask.GetMask("Default", "Walls");
            }

            Vector3 extents = bounds.extents;
            extents.y = Mathf.Max(0.01f, extents.y - FloorClearance);
            Vector3 centre = bounds.center + (Vector3.up * FloorClearance);
            int count = Physics.BoxCastNonAlloc(centre, extents, delta / distance, Hits, Quaternion.identity, distance,
                Mask, QueryTriggerInteraction.Ignore);

            bool hit = false;
            hitDistance = distance;
            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = Hits[i];
                if (candidate.collider == null || candidate.collider.transform.IsChildOf(target))
                {
                    continue;
                }

                // The box starts inside it: the cast says so at no distance and with no normal. Out or along is free,
                // further in stops here (DragRules.OverlapStopsMove).
                float candidateDistance = candidate.distance;
                Vector3 candidateNormal = candidate.normal;
                if (candidateDistance <= 0f
                    && !DragRules.OverlapStopsMove(delta, AwayFrom(candidate.collider, centre), out candidateNormal))
                {
                    continue;
                }

                if (candidateDistance < hitDistance)
                {
                    hitDistance = Mathf.Max(0f, candidateDistance);
                    hitNormal = candidateNormal;
                    hit = true;
                }
            }

            return hit;
        }

        /// <summary>
        /// From <paramref name="other"/> to <paramref name="centre"/>: from its nearest point, or from its middle when the
        /// centre is inside it. A non-convex mesh has no nearest point, so its bounds stand in.
        /// </summary>
        private static Vector3 AwayFrom(Collider other, Vector3 centre)
        {
            Vector3 closest = other is BoxCollider or SphereCollider or CapsuleCollider or MeshCollider { convex: true }
                ? other.ClosestPoint(centre)
                : other.ClosestPointOnBounds(centre);
            Vector3 away = centre - closest;
            return away.sqrMagnitude > 1e-8f ? away : centre - other.bounds.center;
        }

        private static bool TryGetSolidBounds(Transform target, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Collider solid in target.GetComponentsInChildren<Collider>())
            {
                if (!solid.enabled || solid.isTrigger)
                {
                    continue;
                }

                if (any)
                {
                    bounds.Encapsulate(solid.bounds);
                }
                else
                {
                    bounds = solid.bounds;
                }

                any = true;
            }

            return any;
        }
    }
}
