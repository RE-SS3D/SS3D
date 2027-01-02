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

        /// <summary>Half of the gap an open door leaves between its leaves (0.8 m), less room to line up with it.</summary>
        private const float HalfDoor = 0.35f;

        /// <summary>How far past <see cref="HalfDoor"/> a door's frame may start, off the middle of it as the piece may be.</summary>
        private const float FrameReach = 0.12f;

        /// <summary>Half as wide as a body, less a little: it passes wherever one walked.</summary>
        private const float HalfWalker = 0.2f;

        /// <summary>Half as wide as is swept of a piece <see cref="OnRails"/>.</summary>
        private const float HalfRail = 0.2f;

        /// <summary>How far to the side each try of a <see cref="Sidestep"/> looks, and how far ahead it must be clear there.</summary>
        private const float SidestepBy = 0.07f;
        private const float SidestepAhead = 0.3f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static int Mask = -1;

        private readonly Collider[] _around = new Collider[16];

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
        /// Caught in a place it is too big for, it is cast smaller and brushes the walls until it stands clear again. A piece that
        /// turns is cast no longer than a tile, no wider than a door, and turns freely. Any other is cast no wider than a door across the way it goes
        /// (<see cref="TrySqueeze"/>): a crate fills its tile and an open door is narrower than that.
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

        /// <summary>
        /// Squeezes a piece that turns past what holds it up (<see cref="Squeezing"/>), once it is <paramref name="late"/>, and ends
        /// a squeeze that is through.
        /// </summary>
        public void Squeeze(Transform target, bool late) => Squeezing = HasBox
            && (Turns ? late || (Squeezing && _fit.Overlaps(target)) : Squeezing && Crowded(target, target.position));

        /// <summary>
        /// Starts to squeeze a piece that doesn't turn through what stopped it dead on its way along <paramref name="along"/>, if
        /// that is a gap as wide as a door, straight ahead or a step to the side; a wall or its corner stops it as before.
        /// </summary>
        public bool TrySqueeze(Transform target, Vector3 along)
        {
            along.y = 0f;
            if (Turns || Squeezing || !HasBox || along.sqrMagnitude < 1e-6f)
            {
                return false;
            }

            Squeezing = true;
            Squeezing = IsClearAhead(target, target.position, along.normalized) || TryFindSidestep(target, along.normalized, out _);
            return Squeezing;
        }

        /// <summary>A squeezed piece that stands in a wall on one side only comes off it, up to <paramref name="most"/>; between two it stays.</summary>
        public void EaseOut(Transform target, Vector3 along, float most)
        {
            if (Turns || !Squeezing || !Crowded(target, target.position))
            {
                return;
            }

            Vector3 side = Vector3.Cross(Vector3.up, Mathf.Abs(along.x) > Mathf.Abs(along.z) ? Vector3.right : Vector3.forward);
            for (int way = -1; way <= 1; way += 2)
            {
                Vector3 aside = side * (way * (HalfTile - HalfDoor + SidestepBy));
                if (!Crowded(target, target.position + aside))
                {
                    target.position += Vector3.ClampMagnitude(aside, most);
                    return;
                }
            }
        }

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
            if (!TryFindSidestep(target, along.normalized, out Vector3 aside))
            {
                return false;
            }

            target.position += Vector3.ClampMagnitude(aside, most);
            return true;
        }

        private bool TryFindSidestep(Transform target, Vector3 ahead, out Vector3 aside)
        {
            if (TryFindLane(target, ahead, out aside))
            {
                return true;
            }

            Vector3 side = Vector3.Cross(Vector3.up, ahead);
            for (float off = SidestepBy; off <= HalfTile; off += SidestepBy)
            {
                for (int way = -1; way <= 1; way += 2)
                {
                    aside = side * (off * way);
                    if (!TrySweep(target, aside, out _) && IsClearAhead(target, target.position + aside, ahead))
                    {
                        return true;
                    }
                }
            }

            aside = Vector3.zero;
            return false;
        }

        // To the middle of its row of tiles: a crate all but fills a tile, so nowhere else does it go through a gap of one.
        private bool TryFindLane(Transform target, Vector3 ahead, out Vector3 aside)
        {
            MapFrame frame = TileMaps.FrameHolding(target);
            Vector3 tile = frame.ToMap(target.position);
            Vector3 off = frame.ToWorld(new Vector3(Mathf.Round(tile.x), tile.y, Mathf.Round(tile.z))) - target.position;
            bool alongX = Mathf.Abs(ahead.x) > Mathf.Abs(ahead.z);
            aside = alongX ? new Vector3(0f, 0f, off.z) : new Vector3(off.x, 0f, 0f);
            Vector3 straight = alongX ? new Vector3(Mathf.Sign(ahead.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(ahead.z));
            return !Turns && !Squeezing && aside.sqrMagnitude > 1e-6f && !TrySweep(target, aside, out _)
                && IsClearAhead(target, target.position + aside, straight);
        }

        private bool IsClearAhead(Transform target, Vector3 from, Vector3 ahead) =>
            !TryCast(target, from, Facing(target), ahead * SidestepAhead, CastExtents(ahead), out _, out _)
            && (Turns || !Squeezing || IsBetween(target, from, ahead));

        // Whether it is too wide for a door and something ahead stands on both sides of a door's width: a gap, not a wall's corner.
        private bool IsBetween(Transform target, Vector3 from, Vector3 ahead)
        {
            bool alongX = Mathf.Abs(ahead.x) > Mathf.Abs(ahead.z);
            const float half = FrameReach / 2f;
            if ((alongX ? _extents.z : _extents.x) <= HalfDoor)
            {
                return false;
            }

            Vector3 flank = alongX ? new Vector3(_extents.x, _extents.y, half) : new Vector3(half, _extents.y, _extents.z);
            Vector3 aside = (alongX ? Vector3.forward : Vector3.right) * (HalfDoor + half);
            return TryCast(target, from + aside, Quaternion.identity, ahead * SidestepAhead, flank, out _, out _)
                && TryCast(target, from - aside, Quaternion.identity, ahead * SidestepAhead, flank, out _, out _);
        }

        // Whether its whole box stands in something at a place.
        private bool Crowded(Transform target, Vector3 at)
        {
            int count = Physics.OverlapBoxNonAlloc(BoxCentre(target, at), Trimmed(_extents), _around, Facing(target), SweepMask,
                QueryTriggerInteraction.Ignore);
            float deck = count > 0 ? DeckUnder(target) : 0f;
            for (int i = 0; i < count; i++)
            {
                if (!Ignores(target, _around[i], deck))
                {
                    return true;
                }
            }

            return false;
        }

        // Half-size of what is cast. Squeezing, no wider than a door across the way it goes.
        private Vector3 CastExtents(Vector3 delta)
        {
            if (!Squeezing)
            {
                return _extents;
            }

            if (Turns)
            {
                return new Vector3(Mathf.Min(_extents.x, HalfDoor), _extents.y, Mathf.Min(_extents.z, HalfTile));
            }

            return Mathf.Abs(delta.x) > Mathf.Abs(delta.z)
                ? new Vector3(_extents.x, _extents.y, Mathf.Min(_extents.z, HalfDoor))
                : new Vector3(Mathf.Min(_extents.x, HalfDoor), _extents.y, _extents.z);
        }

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
            TryCast(target, target.position, Facing(target), delta, OnRails ? RailExtents(delta) : CastExtents(delta), out hitDistance, out hitNormal);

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
            Vector3 extents = Trimmed(half);
            Vector3 centre = BoxCentre(target, from);
            int count = Physics.BoxCastNonAlloc(centre, extents, delta / distance, Hits, facing, distance,
                SweepMask, QueryTriggerInteraction.Ignore);

            bool hit = false;
            float deck = count > 0 ? DeckUnder(target) : 0f;
            hitDistance = distance;
            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = Hits[i];
                if (Ignores(target, candidate.collider, deck))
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

        private static int SweepMask => Mask == -1 ? Mask = LayerMask.GetMask("Default", "Walls") : Mask;

        private Vector3 BoxCentre(Transform target, Vector3 at) => at + (Facing(target) * _centreOffset) + (Vector3.up * FloorClearance);

        private bool Ignores(Transform target, Collider thing, float deck) =>
            thing == null || thing.transform.IsChildOf(target) || DeckSteps.IsStep(thing) || PassesOver(thing, deck)
            || (PassesLoose && thing.GetComponentInParent<IDragTarget>() != null);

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
