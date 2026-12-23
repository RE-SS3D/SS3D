#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Utils;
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

        /// <summary>Half of a tile, less a little to pass between two walls.</summary>
        private const float HalfTile = 0.42f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static int Mask = -1;

        /// <summary>The solid colliders' box relative to the transform, captured while the object was at rest.</summary>
        private Vector3 _centreOffset;
        private Vector3 _extents;

        /// <summary>The box that is cast: <see cref="_extents"/>, or no longer than a tile for a piece that turns.</summary>
        private Vector3 _castExtents;

        public bool HasBox { get; private set; }

        /// <summary>
        /// The box turns with the object: a long piece on wheels, which swings its end toward the pull
        /// (<see cref="DragRules.TurnToPull"/>). It is cast no longer than a tile, so it goes wherever any other piece does; its
        /// ends may brush a door frame on the way round.
        /// </summary>
        public bool Turns { get; private set; }

        /// <summary>
        /// Takes the box from <paramref name="target"/>'s solid colliders. Call it with the object at rest, so those
        /// colliders' bounds are in step with its transform.
        /// </summary>
        public void Capture(Transform target, bool turns = false)
        {
            Turns = turns;
            HasBox = TryGetSolidBounds(target, turns, out Bounds solid);
            if (HasBox)
            {
                _centreOffset = turns ? solid.center : solid.center - target.position;
                _extents = solid.extents;
                _castExtents = turns ? new Vector3(Mathf.Min(_extents.x, HalfTile), _extents.y, Mathf.Min(_extents.z, HalfTile)) : _extents;
            }
        }

        public void Clear() => HasBox = false;

        /// <summary>How far the box reaches from the pivot toward <paramref name="toward"/> on the deck (<see cref="DragRules.BoxReach"/>); 0 without one.</summary>
        public float Reach(Transform target, Vector3 toward) =>
            HasBox ? DragRules.BoxReach(_centreOffset, _extents, Quaternion.Inverse(Facing(target)) * toward) : 0f;

        private Quaternion Facing(Transform target) => Turns ? Quaternion.Euler(0f, target.eulerAngles.y, 0f) : Quaternion.identity;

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
            Quaternion facing = Facing(target);
            Bounds bounds = new(target.position + (facing * _centreOffset), _castExtents * 2f);

            if (Mask == -1)
            {
                Mask = LayerMask.GetMask("Default", "Walls");
            }

            Vector3 extents = bounds.extents;
            extents.y = Mathf.Max(0.01f, extents.y - FloorClearance);
            Vector3 centre = bounds.center + (Vector3.up * FloorClearance);
            int count = Physics.BoxCastNonAlloc(centre, extents, delta / distance, Hits, facing, distance,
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
            Vector3 closest = other.NearestPoint(centre);
            Vector3 away = centre - closest;
            return away.sqrMagnitude > 1e-8f ? away : centre - other.bounds.center;
        }

        // In the world, or relative to the target and its turn.
        private static bool TryGetSolidBounds(Transform target, bool local, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Collider solid in target.GetComponentsInChildren<Collider>())
            {
                if (!solid.enabled || solid.isTrigger)
                {
                    continue;
                }

                Bounds box = local ? LocalBounds(target, solid) : solid.bounds;
                if (any)
                {
                    bounds.Encapsulate(box);
                }
                else
                {
                    bounds = box;
                }

                any = true;
            }

            return any;
        }

        private static Bounds LocalBounds(Transform target, Collider solid)
        {
            BoxCollider box = solid as BoxCollider;
            Vector3 centre = box != null ? box.center : solid.bounds.center;
            Vector3 half = box != null ? box.size / 2f : solid.bounds.extents;
            Matrix4x4 toTarget = box != null ? target.worldToLocalMatrix * solid.transform.localToWorldMatrix : target.worldToLocalMatrix;
            Bounds bounds = new(toTarget.MultiplyPoint3x4(centre), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 side = new((corner & 1) == 0 ? -half.x : half.x, (corner & 2) == 0 ? -half.y : half.y, (corner & 4) == 0 ? -half.z : half.z);
                bounds.Encapsulate(toTarget.MultiplyPoint3x4(centre + side));
            }

            return bounds;
        }
    }
}
