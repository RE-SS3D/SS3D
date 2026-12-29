using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Grabbing
{
    /// <summary>
    /// Throwing the person you hold (main-hud.md §7, combat.md §5): R, then a click, in harm and with the active hand empty. The
    /// hand goes out with the shove's reach, and when it gets there they leave the holder's arms as a ragdoll. The instance is
    /// that flight, on the server: the first person in the way goes down too, and a wall hurts.
    /// <see cref="BodyDraggable"/> has the thrower's request and ticks the thrown one's flight.
    /// </summary>
    public sealed class BodyThrow : IBodyFlight
    {
        /// <summary>
        /// The two pass through each other until they are this far apart, m, or this long, seconds: they start in the thrower's
        /// arms, and caught on those they went half as far.
        /// </summary>
        private const float ApartDistance = 1.1f;
        private const float ApartSeconds = 2f;

        /// <summary>The flight is over by then, seconds, or once they go slower than this, m/s.</summary>
        private const float MostSeconds = 1.5f;
        private const float SlowSpeed = 1.2f;

        /// <summary>Their speed is taken over this long, seconds, which also lets the launch reach their hips.</summary>
        private const float PaceSeconds = 0.15f;

        /// <summary>
        /// Someone is hit this far ahead of their hips, and this far to a side of their way, m: arms and legs get there first.
        /// </summary>
        private const float PersonReach = 0.9f;
        private const float PersonWidth = 0.5f;

        /// <summary>A wall this far ahead of their hips is hit, m; what is swept along is this thick.</summary>
        private const float WallReach = 0.35f;
        private const float WallRadius = 0.15f;

        /// <summary>The hand goes out at chest height, m.</summary>
        private const float HandHeight = 1.1f;

        private readonly BodyDraggable _body;
        private readonly BodyDraggable _thrower;
        private readonly Vector3 _way;
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private readonly int _solid = LayerMask.GetMask("Default", "Walls");
        private readonly float _startedAt = Time.time;
        private readonly BodyPass _pastThrower;
        private Vector3 _last;
        private Vector3 _paceFrom;
        private float _paceAt;
        private bool _landed;

        private BodyThrow(BodyDraggable body, BodyDraggable thrower, Vector3 way)
        {
            _body = body;
            _thrower = thrower;
            _way = way;
            _last = _paceFrom = body.BodyPosition;
            _pastThrower = new BodyPass(body, thrower);
        }

        /// <summary>Whether <paramref name="thrower"/> holds someone it could throw now: on the owner for the aim, on the server for the throw.</summary>
        public static bool MayThrow(NetworkBehaviour thrower, out BodyDraggable held) =>
            BodyGrab.TryGetHeld(thrower.NetworkObject, out held)
            && held.Grab.Stage != GrabStage.Drag
            && BodyGrab.MeansHarm(thrower)
            && thrower.TryGetComponent(out Hands hands) && hands.SelectedHand != null && hands.SelectedHand.IsEmpty()
            && (!thrower.TryGetComponent(out HumanoidBodyStateMachine body) || body.CanPerformAction());

        /// <summary>Owner, every frame of throw mode: whoever holds someone turns to the cursor with them.</summary>
        public static void OwnerAim(NetworkBehaviour thrower, Vector3 aim, float seconds)
        {
            if (MayThrow(thrower, out _) && thrower.TryGetComponent(out HumanoidController controller))
            {
                controller.FaceThrow(InteractionFacing.YawToward(thrower.transform, aim), seconds);
            }
        }

        /// <summary>Owner: throws whoever it holds at <paramref name="aim"/>. False when there is nobody to throw.</summary>
        public static bool OwnerThrow(NetworkBehaviour thrower, Vector3 aim)
        {
            if (!MayThrow(thrower, out BodyDraggable held) || !thrower.TryGetComponent(out InteractionController interactions)
                || !thrower.TryGetComponent(out BodyDraggable own)
                || !interactions.BeginOwnerHandAction(InteractionAnimation.Shove, ReachToward(own, held, aim)))
            {
                return false;
            }

            own.CmdThrowHeld(GridPoint.At(aim));
            interactions.HoverCursor.Confirm(CursorConfirm.Place);
            return true;
        }

        /// <summary>Server: <paramref name="thrower"/>'s player asked. They go when the hand gets there, if it all still holds then.</summary>
        internal static void ServerAsked(BodyDraggable thrower, GridPoint aim)
        {
            if (!thrower.TryGetComponent(out InteractionController interactions))
            {
                return;
            }

            if (!MayThrow(thrower, out BodyDraggable held)
                || !interactions.ServerRunHandAction(InteractionAnimation.Shove, ReachToward(thrower, held, aim),
                    () => MayThrow(thrower, out BodyDraggable now) && now == held, () => ServerThrow(thrower, held, aim)))
            {
                interactions.RejectInteractionForOwner();
            }
        }

        private static void ServerThrow(BodyDraggable thrower, BodyDraggable held, Vector3 aim)
        {
            if (!held.TryGetComponent(out Ragdoll ragdoll))
            {
                return;
            }

            float distance = GrabRules.ThrowAt(thrower.transform.position, thrower.transform.forward, aim, held.Grab.Stage, out Vector3 way);
            // From where they are held, a step to the side, so that they land on the spot.
            Vector3 path = thrower.transform.position + (way * distance) - held.BodyPosition;
            path.y = 0f;
            way = path.sqrMagnitude > 0.01f ? path.normalized : way;
            InteractionNarration.Raise(new InteractionNarration(GrabLines.Thrown, GrabLines.Public, thrower.NetworkObject, held.NetworkObject, null));
            held.ServerSetDrag(false, thrower.transform);
            MeleeAudio.ServerPlayShove(held.BodyPosition);
            ragdoll.ServerKnockdownAtLeast(GrabRules.ThrownSeconds);
            // Magnetic boots keep their wearer where they are: they only go down.
            ragdoll.ServerApplyBlast(way * GrabRules.ThrowSpeed(path.magnitude), false);
            held.ServerFly(new BodyThrow(held, thrower, way));
        }

        /// <summary>Server, every physics step. False once they have landed or hit something, and are clear of the thrower.</summary>
        public bool ServerTick()
        {
            _landed = _landed || !Flies();
            Vector3 apart = _thrower != null ? _body.BodyPosition - _thrower.transform.position : _way * ApartDistance;
            apart.y = 0f;
            if (!_landed || (apart.sqrMagnitude < ApartDistance * ApartDistance && Time.time - _startedAt < ApartSeconds))
            {
                return true;
            }

            ServerEnd();
            return false;
        }

        public void ServerBegin() => _pastThrower.Begin();

        public void ServerEnd() => _pastThrower.End();

        private bool Flies()
        {
            float flown = Time.time - _startedAt;
            Vector3 now = _body.BodyPosition;
            Vector3 from = _last;
            _last = now;
            // Over a while, not a step: the body moves unevenly from one physics step to the next.
            if (flown - _paceAt >= PaceSeconds)
            {
                bool slow = Vector3.Dot(now - _paceFrom, _way) < SlowSpeed * (flown - _paceAt);
                _paceFrom = now;
                _paceAt = flown;
                if (slow)
                {
                    return false;
                }
            }

            return flown <= MostSeconds && !HitsSomeone(now) && !HitsWall(from, Mathf.Max(0f, Vector3.Dot(now - from, _way)));
        }

        private bool HitsSomeone(Vector3 now)
        {
            foreach (BodyDraggable other in SceneRegistry<BodyDraggable>.All)
            {
                if (other == null || other == _body || other == _thrower || other.OutOfReach)
                {
                    continue;
                }

                Vector3 apart = other.BodyPosition - now;
                apart.y = 0f;
                float ahead = Vector3.Dot(apart, _way);
                if (ahead < 0f || ahead > PersonReach || (apart - (_way * ahead)).sqrMagnitude > PersonWidth * PersonWidth
                    || !other.TryGetComponent(out Ragdoll ragdoll) || ragdoll.Presentation != BodyPresentationState.Locomotion
                    || IsWallBetween(now, apart, other.transform))
                {
                    continue;
                }

                InteractionNarration.Raise(new InteractionNarration(GrabLines.Crashed, GrabLines.Public, _body.NetworkObject, other.NetworkObject, null));
                ragdoll.ServerKnockdownAtLeast(GrabRules.ThrownSeconds, now, brace: true);
                return true;
            }

            return false;
        }

        /// <summary>Someone close behind a thin pane is within reach before the pane is. At the height of the thrown one's hips.</summary>
        private bool IsWallBetween(Vector3 now, Vector3 apart, Transform other)
        {
            int count = Physics.RaycastNonAlloc(now, apart.normalized, _hits, apart.magnitude, _solid, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (IsWall(_hits[i]) && !_hits[i].transform.IsChildOf(other))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Not the floor, nor a loose item, nor what the cast starts inside, nor the two of them.</summary>
        private bool IsWall(RaycastHit hit) =>
            hit.collider != null && hit.distance > 0f && hit.normal.y <= 0.5f && (hit.rigidbody == null || hit.rigidbody.isKinematic)
            && !hit.transform.IsChildOf(_body.transform) && (_thrower == null || !hit.transform.IsChildOf(_thrower.transform));

        private bool HitsWall(Vector3 from, float along)
        {
            int count = Physics.SphereCastNonAlloc(from, WallRadius, _way, _hits, along + WallReach, _solid, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!IsWall(_hits[i]))
                {
                    continue;
                }

                if (_body.TryGetComponent(out HumanHealthController health))
                {
                    health.ApplyDamage(BodyZone.Chest, GrabRules.WallBrute, 0f);
                }

                return true;
            }

            return false;
        }

        /// <summary>Where the hand goes: past them, the way they are thrown, at the height it has them.</summary>
        private static Vector3 ReachToward(BodyDraggable thrower, BodyDraggable held, Vector3 aim)
        {
            Vector3 feet = thrower.transform.position;
            GrabRules.ThrowAt(feet, thrower.transform.forward, aim, held.Grab.Stage, out Vector3 way);
            return feet + way + (Vector3.up * HandHeight);
        }
    }
}
