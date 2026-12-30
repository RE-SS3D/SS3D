using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// What a climb (catalog U45) asks of the body and of the room round the furniture: whether the body may, where it stands to
    /// climb, where it comes up, and who is on top. The rules themselves are <see cref="ClimbRules"/>.
    /// </summary>
    public static class ClimbSpace
    {
        /// <summary>The standing body's capsule, as its CharacterController.</summary>
        private const float BodyRadius = 0.25f;
        private const float BodyHeight = 1.27f;

        /// <summary>The capsule is lifted this far off what it stands on, so that and the next table along don't count.</summary>
        private const float Clearance = 0.06f;

        /// <summary>A body whose edge is no further than this may climb from where it stands, when there's no room right at the edge.</summary>
        private const float ClimbFromHere = 0.6f;

        /// <summary>Feet this close to a top, metres, are on it.</summary>
        private const float OnTop = 0.12f;

        [RoundScoped]
        private static readonly Collider[] Overlaps = new Collider[32];

        [RoundScoped]
        private static readonly RaycastHit[] Hits = new RaycastHit[32];

        [RoundScoped]
        private static readonly List<Vector2> Spots = new(10);

        /// <summary>Whether <paramref name="body"/> is in a state to climb (<see cref="ClimbRules.Check"/>), read the same on every peer.</summary>
        public static ClimbRefusal Check(HumanoidBodyStateMachine body)
        {
            BodyAnimationSnapshot snapshot = body.Snapshot;
            bool upright = !StowRegistry.IsStowed(body.gameObject) && (!body.TryGetComponent(out Ragdoll ragdoll) || ragdoll.TakesUprightPushes);
            return ClimbRules.Check(new ClimbingBody
            {
                State = upright ? snapshot.State : BodyState.Ragdoll,
                Floats = snapshot.IsFloating,
                Drags = DragRegistry.TryGetTarget(body.NetworkObject, out _),
                IsDragged = snapshot.IsBeingDragged,
                CarriesMachine = CarryHands.IsCarrying(body.NetworkObject),
            });
        }

        /// <summary>Where the server has <paramref name="body"/>, not where a host draws it.</summary>
        public static Vector3 RootOf(GameObject body) =>
            body.TryGetComponent(out HumanoidLivingController living) ? living.ServerRoot : body.transform.position;

        /// <summary>
        /// Whether <paramref name="surface"/> is something to climb for a body standing at <paramref name="root"/>: close, higher than
        /// a step above its feet, and low enough to stand on.
        /// </summary>
        public static bool IsWithinReach(in ClimbSurface surface, Vector3 root) =>
            ClimbRules.IsClimbHeight(surface.Height) && surface.Height - root.y > ClimbRules.StepHeight
            && ClimbRules.IsInReach(surface.ToPlane(root), surface.HalfSize);

        /// <summary>
        /// Where <paramref name="body"/> stands to climb <paramref name="surface"/>, facing it, with room on top and nothing solid on
        /// the way there. Past a corner there are two sides to climb from: the nearer first, then the other (a glass pane may
        /// stand on one of them).
        /// </summary>
        public static bool TryFindWayUp(in ClimbSurface surface, Transform furniture, GameObject body, out Vector3 stand, out Quaternion facing)
        {
            Vector3 root = RootOf(body);
            if (TryFindStand(surface, furniture, body, root, false, out stand, out facing)
                && TryFindLanding(surface, furniture, body, stand, out _))
            {
                return true;
            }

            return surface.IsPastACorner(root) && TryFindStand(surface, furniture, body, root, true, out stand, out facing)
                && TryFindLanding(surface, furniture, body, stand, out _);
        }

        /// <summary>
        /// Right at the nearest edge (or the corner's other side), or where it is when something (a chair) stands there and it is
        /// near enough.
        /// </summary>
        private static bool TryFindStand(in ClimbSurface surface, Transform furniture, GameObject body, Vector3 root, bool otherSide,
            out Vector3 stand, out Quaternion facing)
        {
            Vector3 edge = surface.NearestEdge(root, out Vector3 outward, otherSide);
            facing = Quaternion.LookRotation(-outward, Vector3.up);
            stand = edge + (outward * ClimbRules.StandOff);
            stand.y = root.y;
            if (HasRoom(stand, furniture, body) && HasFloor(stand) && IsWayClear(root, stand, furniture, body))
            {
                return true;
            }

            stand = root;
            Vector3 gap = edge - root;
            gap.y = 0f;
            return !otherSide && gap.sqrMagnitude <= ClimbFromHere * ClimbFromHere;
        }

        /// <summary>
        /// The first spot on <paramref name="surface"/> with room for a standing body and nothing solid between it and
        /// <paramref name="from"/>, where the climb begins (a glass pane along the edge), nearest that first.
        /// </summary>
        public static bool TryFindLanding(in ClimbSurface surface, Transform furniture, GameObject body, Vector3 from, out Vector3 landing)
        {
            ClimbRules.LandingSpots(surface.ToPlane(from), surface.HalfSize, BodyRadius, Spots);
            foreach (Vector2 spot in Spots)
            {
                landing = surface.ToWorld(spot);
                // At the height it stands at up there, so what it climbs past beside the furniture (a chair) doesn't count.
                if (HasRoom(landing, furniture, body) && IsWayClear(new Vector3(from.x, landing.y, from.z), landing, furniture, body))
                {
                    return true;
                }
            }

            landing = default;
            return false;
        }

        /// <summary>
        /// A body on <paramref name="surface"/>, standing or lying, alive or dead; null when nobody is. A floating one weighs
        /// nothing, so it only counts when <paramref name="floating"/>.
        /// </summary>
        public static BodyDraggable FindBodyOn(in ClimbSurface surface, bool floating)
        {
            // Not the walking bodies (BodySoftContact): a player's death takes the living controller off the corpse.
            foreach (BodyDraggable body in SceneRegistry<BodyDraggable>.All)
            {
                if (body == null || StowRegistry.IsStowed(body.gameObject) || SeatRegistry.TryGetSeatOf(body.gameObject, out ISeat _))
                {
                    continue;
                }

                Vector3 root = RootOf(body.gameObject);
                if (Mathf.Abs(root.y - surface.Height) <= OnTop && surface.IsOver(root, BodyRadius * 0.5f)
                    && (floating || !IsFloating(body, root)))
                {
                    return body;
                }
            }

            return null;
        }

        /// <summary>A corpse takes no steps, so nothing keeps its floating state up to date: ask what holds it there.</summary>
        private static bool IsFloating(BodyDraggable body, Vector3 root) =>
            body.TryGetComponent(out HumanoidLivingController _) && body.TryGetComponent(out HumanoidBodyStateMachine state)
                ? state.Snapshot.IsFloating
                : HumanoidSpaceSupport.GetSupportFor(body, root) == HumanoidSupportState.Unsupported;

        /// <summary>
        /// Whether a body fits standing at <paramref name="feet"/>. The furniture climbed, other people (who make way) and loose
        /// items (which are stood among) don't count.
        /// </summary>
        private static bool HasRoom(Vector3 feet, Transform furniture, GameObject body)
        {
            Vector3 bottom = feet + (Vector3.up * (BodyRadius + Clearance));
            Vector3 top = feet + (Vector3.up * (BodyHeight - BodyRadius));
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, BodyRadius, Overlaps, StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers),
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (IsInTheWay(Overlaps[i], furniture, body))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool HasFloor(Vector3 feet) =>
            Physics.Raycast(feet + (Vector3.up * ClimbRules.StepHeight), Vector3.down, ClimbRules.StepHeight * 2f,
                StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers), QueryTriggerInteraction.Ignore);

        /// <summary>Nothing solid stands between a body with its feet at <paramref name="from"/> and <paramref name="to"/>.</summary>
        private static bool IsWayClear(Vector3 from, Vector3 to, Transform furniture, GameObject body)
        {
            // Every hit, not the first: a person or an item may stand in front of the pane.
            Vector3 way = to - from;
            int count = Physics.RaycastNonAlloc(from + (Vector3.up * (BodyHeight * 0.5f)), way.normalized, Hits, way.magnitude,
                StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (IsInTheWay(Hits[i].collider, furniture, body))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsInTheWay(Collider hit, Transform furniture, GameObject body) =>
            hit != null && !hit.transform.IsChildOf(furniture) && !hit.transform.IsChildOf(body.transform)
            && hit.GetComponentInParent<HumanoidBodyStateMachine>() == null && hit.GetComponentInParent<Item>() == null;

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Overlaps, 0, Overlaps.Length);
            Array.Clear(Hits, 0, Hits.Length);
            Spots.Clear();
            return 0;
        }
    }
}
