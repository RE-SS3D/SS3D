#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// The box around a piece of furniture's solid colliders, cast along a move on the deck so the move stops 2 cm short
    /// of a wall, a window or a closed door leaf (<see cref="DragRules.SweptStep"/>). Bodies and items (other layers) and
    /// the furniture's own colliders don't stop it, and a box that starts overlapping something (a chair its sitter rolled
    /// into a table) may move out of it or along it, never further in. It passes over low fittings on the floor
    /// (<see cref="PassesOver"/>) and goes up onto a low step (<see cref="IDeckStep"/>). A drag on a rope (<see cref="RopeDrag"/>) and a
    /// shove's slide (<c>FurnitureShove</c>) move furniture through it.
    /// </summary>
    public sealed class DeckSweep
    {
        private const float FloorClearance = 0.06f;

        /// <summary>Half of a tile, less a little to pass between two walls.</summary>
        private const float HalfTile = 0.42f;

        /// <summary>Half as wide as a body, less a little: it passes wherever one walked.</summary>
        private const float HalfWalker = 0.2f;

        /// <summary>Half as wide as is swept of a piece <see cref="OnRails"/>.</summary>
        private const float HalfRail = 0.2f;

        /// <summary>How far to the side each try of a <see cref="Sidestep"/> looks, and how far ahead it must be clear there.</summary>
        private const float SidestepBy = 0.07f;
        private const float SidestepAhead = 0.3f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static int Mask = -1;

        /// <summary>The solid colliders' box relative to the transform, captured while the object was at rest.</summary>
        private Vector3 _centreOffset;
        private Vector3 _extents;

        /// <summary>For a piece that turns: whether it fits where it turns to.</summary>
        private readonly DeckFit _fit = new();

        public bool HasBox { get; private set; }

        /// <summary>
        /// The box turns with the object: a long piece on wheels, which swings its end toward the pull
        /// (<see cref="DragSwing"/>), where there is room to (<see cref="Turn"/>).
        /// </summary>
        public bool Turns { get; private set; }

        /// <summary>
        /// A piece that turns, caught in a place it is too long for: it is cast no longer than a tile and turns freely, so it goes
        /// wherever any other piece does, its ends brushing the walls, until it stands clear again.
        /// </summary>
        public bool Squeezing { get; private set; }

        /// <summary>
        /// A machine takes it down the middle of a line one tile wide (a conveyor belt, a mass driver): what stands beside the
        /// line doesn't stop it, so a locker as wide as the tile goes through a gap whose walls bulge a little.
        /// </summary>
        public bool OnRails { get; set; }

        /// <summary>Other loose things don't stop it either: a mass driver throws a heap of crates, and none may stay behind.</summary>
        public bool PassesLoose { get; set; }

        /// <summary>
        /// Takes the box from <paramref name="target"/>'s solid colliders. Call it with the object at rest, so those
        /// colliders' bounds are in step with its transform.
        /// </summary>
        public void Capture(Transform target, bool turns = false)
        {
            Turns = turns;
            Squeezing = false;
            HasBox = TryGetSolidBounds(target, turns, out Bounds solid);
            if (HasBox)
            {
                _centreOffset = turns ? solid.center : solid.center - target.position;
                _extents = solid.extents;
                if (turns)
                {
                    _fit.Capture(target, _centreOffset + (Vector3.up * FloorClearance), Trimmed(_extents));
                }
            }
        }

        public void Clear() => HasBox = false;

        /// <summary>How far the box reaches from the pivot toward <paramref name="toward"/> on the deck (<see cref="DragRules.BoxReach"/>); 0 without one.</summary>
        public float Reach(Transform target, Vector3 toward) =>
            HasBox ? DragRules.BoxReach(_centreOffset, _extents, Quaternion.Inverse(Facing(target)) * toward) : 0f;

        /// <summary>
        /// Whether furniture on a deck at height <paramref name="deck"/> passes over <paramref name="thing"/>: fixed, and no
        /// higher than a step (<see cref="DragRules.StepOverHeight"/>). A canister has to get onto its connector port. What can
        /// be moved itself is bumped into, however low it is: the janitorial cart's base, a cell charger put down on the floor.
        /// </summary>
        public static bool PassesOver(Collider thing, float deck) =>
            thing.bounds.max.y <= deck + DragRules.StepOverHeight && thing.GetComponentInParent<IDragTarget>() == null
            && thing.GetComponentInParent<IMovableTileObject>() == null;

        /// <summary>The height of the deck <paramref name="target"/> is on, which one standing on a connector port is above.</summary>
        internal static float DeckUnder(Transform target) => TileMaps.FrameHolding(target).ToWorld(Vector3.zero).y;

        /// <summary>Turns <paramref name="target"/> to <paramref name="facing"/>, off a wall it would swing into; it waits, and this is false, while there is no room.</summary>
        public bool Turn(Transform target, Quaternion facing)
        {
            if (Squeezing)
            {
                target.rotation = facing;
                return true;
            }

            return _fit.Turn(target, facing);
        }

        /// <summary>Squeezes a piece that turns past what holds it up (<see cref="Squeezing"/>), once it is <paramref name="late"/>.</summary>
        public void Squeeze(Transform target, bool late) => Squeezing = Turns && HasBox && (late || (Squeezing && _fit.Overlaps(target)));

        /// <summary>
        /// Whether a dragger could walk straight from <paramref name="target"/> to <paramref name="point"/>: a box narrower than
        /// they are gets there. The box faces the way there, so the answer doesn't change as the piece turns.
        /// </summary>
        public bool IsOpen(Transform target, Vector3 point)
        {
            Vector3 delta = point - target.position;
            delta.y = 0f;
            return delta.sqrMagnitude < 1e-6f || !TryCast(target, target.position, Quaternion.LookRotation(delta), delta,
                new Vector3(HalfWalker, _extents.y, 0.01f), out _, out _);
        }

        /// <summary>
        /// Moves <paramref name="target"/>, held up on its way along <paramref name="along"/> by the edge of something, up to
        /// <paramref name="most"/> to whichever side it can pass on; false when it can on neither.
        /// </summary>
        public bool Sidestep(Transform target, Vector3 along, float most)
        {
            along.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, along.normalized);
            for (float off = SidestepBy; off <= HalfTile; off += SidestepBy)
            {
                for (int way = -1; way <= 1; way += 2)
                {
                    Vector3 aside = side * (off * way);
                    if (!TrySweep(target, aside, out _)
                        && !TryCast(target, target.position + aside, Facing(target), along.normalized * SidestepAhead, CastExtents, out _, out _))
                    {
                        target.position += Vector3.ClampMagnitude(aside, most);
                        return true;
                    }
                }
            }

            return false;
        }

        // Half-size of what is cast. Squeezing, no longer than a tile.
        private Vector3 CastExtents => Squeezing
            ? new Vector3(Mathf.Min(_extents.x, HalfTile), _extents.y, Mathf.Min(_extents.z, HalfTile)) : _extents;

        private Vector3 RailExtents(Vector3 delta) => Mathf.Abs(delta.x) > Mathf.Abs(delta.z)
            ? new Vector3(Mathf.Min(_extents.x, HalfTile), _extents.y, Mathf.Min(_extents.z, HalfRail))
            : new Vector3(Mathf.Min(_extents.x, HalfRail), _extents.y, Mathf.Min(_extents.z, HalfTile));

        // Off the floor the piece stands on.
        private static Vector3 Trimmed(Vector3 extents) => new(extents.x, Mathf.Max(0.01f, extents.y - FloorClearance), extents.z);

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
        public bool TrySweep(Transform target, Vector3 delta, out float hitDistance, out Vector3 hitNormal) =>
            TryCast(target, target.position, Facing(target), delta, OnRails ? RailExtents(delta) : CastExtents, out hitDistance, out hitNormal);

        private bool TryCast(Transform target, Vector3 from, Quaternion facing, Vector3 delta, Vector3 half, out float hitDistance,
            out Vector3 hitNormal)
        {
            hitDistance = 0f;
            hitNormal = Vector3.zero;
            float distance = delta.magnitude;
            if (!HasBox || distance <= 0f)
            {
                return false;
            }

            // The place from the transform, not the colliders' bounds: with auto sync transforms off, a collider only catches up
            // with this Update-rate move at the next physics step, so its bounds can already sit inside the wall, where a
            // cast has no distance to stop at (owner hand test 2026-11-20: a locker walked through a wall).
            if (Mask == -1)
            {
                Mask = LayerMask.GetMask("Default", "Walls");
            }

            Vector3 extents = Trimmed(half);
            Vector3 centre = from + (Facing(target) * _centreOffset) + (Vector3.up * FloorClearance);
            int count = Physics.BoxCastNonAlloc(centre, extents, delta / distance, Hits, facing, distance,
                Mask, QueryTriggerInteraction.Ignore);

            bool hit = false;
            float deck = count > 0 ? DeckUnder(target) : 0f;
            hitDistance = distance;
            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = Hits[i];
                if (candidate.collider == null || candidate.collider.transform.IsChildOf(target) || DeckSteps.IsStep(candidate.collider)
                    || PassesOver(candidate.collider, deck)
                    || (PassesLoose && candidate.collider.GetComponentInParent<IDragTarget>() != null))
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
