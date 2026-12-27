using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>What a wind or blast knockdown does when its timer runs out.</summary>
    public enum KnockdownRecovery
    {
        /// <summary>The server can't tell yet whether the body is over the deck.</summary>
        Wait,
        StandUp,
        /// <summary>Over open space: get up into Floating instead of lying there for good (R2).</summary>
        Float,
    }

    /// <summary>
    /// Pure rules for moving in zero gravity (Documents/archive/plans/drag-and-zero-g.plan.md R4–R6, Decisions 4–6). Coasting
    /// is planar, like the rest of space float: nothing here lifts a body off the deck plane, and what else lifted it
    /// (<see cref="SettleToDeck"/>) doesn't keep it there; the floating is for the eye alone. The numbers are owner
    /// question 4's first guesses, tuned at the hand test.
    /// </summary>
    public static class ZeroGravityRules
    {
        /// <summary>How far a floating body can reach a structure to push against it.</summary>
        public const float ReachRadius = 1.5f;

        /// <summary>Traction within reach is this share of walking acceleration.</summary>
        public const float TractionShare = 0.25f;

        /// <summary>
        /// A floating body drifting faster than this, m/s, turns to face where it drifts, as a walking one faces where it
        /// goes (owner, 2026-12-20); slower, a crawl with no clear way, it keeps the way it faces.
        /// </summary>
        public const float FaceDriftSpeed = 0.05f;

        /// <summary>Whether a floating body drifts fast enough to turn to face its drift (<see cref="FaceDriftSpeed"/>).</summary>
        public static bool FacesDrift(Vector3 coast) =>
            new Vector2(coast.x, coast.z).sqrMagnitude >= FaceDriftSpeed * FaceDriftSpeed;

        /// <summary>How fast a floating body off the deck's height comes back to it, m/s (<see cref="SettleToDeck"/>).</summary>
        public const float SettleSpeed = 3f;

        /// <summary>
        /// A weightless ragdoll's hips float up to here, metres over the deck: about where a standing body has them, and low
        /// enough that every wall stops it. The ceiling is above the walls (<see cref="StationBounds.LowWallTop"/>).
        /// </summary>
        public const float RagdollFloatHeight = 1f;

        /// <summary>Above <see cref="RagdollFloatHeight"/> a weightless ragdoll sinks at up to this, m/s.</summary>
        public const float RagdollSinkSpeed = 1f;

        /// <summary>How hard it is turned back there, m/s²: about gravity's pull, so a knock upward carries it no further than on the deck.</summary>
        public const float RagdollSinkAcceleration = 10f;

        /// <summary>
        /// A floating body's move back to the deck's height this step, metres, up when positive. A float is planar, but the
        /// controller steps up onto what it drifts over and a ragdoll gets up wherever it was, and with no gravity a body
        /// kept that height: it caught on door frames and drifted over the walls (the owner, 2026-12-27).
        /// </summary>
        public static float SettleToDeck(float height, float seconds) =>
            float.IsNaN(height) ? 0f : Mathf.MoveTowards(height, StationBounds.DeckHeight, SettleSpeed * seconds) - height;

        /// <summary>Over open space a sinking ragdoll's hips stop here, metres over the deck's height: about where a lying body has them.</summary>
        public const float RagdollRestHeight = 0.3f;

        /// <summary>
        /// The change to every bone's vertical speed this frame, m/s, that keeps a weightless ragdoll between the deck and the
        /// wall tops: down to a slow sink while its hips are above <see cref="RagdollFloatHeight"/>. Below that a floor stops
        /// it, and where there is none (<paramref name="deckUnder"/> false) the sink eases out by
        /// <see cref="RagdollRestHeight"/>. The same for all bones, so it goes on tumbling; <paramref name="bodySpeed"/> is the
        /// whole body's, for a tumbling one's hips swing up and down, and a push on each swing would add up.
        /// </summary>
        public static float RagdollSink(float hipsHeight, float bodySpeed, bool deckUnder, float seconds)
        {
            float height = hipsHeight - StationBounds.DeckHeight;
            float sink = -RagdollSinkSpeed * Mathf.InverseLerp(RagdollRestHeight, RagdollFloatHeight, height);
            bool changes = height > RagdollFloatHeight ? bodySpeed > sink : !deckUnder && bodySpeed < sink;
            return changes ? Mathf.MoveTowards(bodySpeed, sink, RagdollSinkAcceleration * seconds) - bodySpeed : 0f;
        }

        /// <summary>
        /// The push one shot gives a floating shooter, m/s: /tg/ <c>fire_casing()</c> calls <c>newtonian_move</c> on the
        /// shooter with the casing's <c>newtonian_force</c>, 1 for a bullet, the same push as an extinguisher's spray here.
        /// </summary>
        public const float ShotDeltaV = 1f;

        /// <summary>/tg/'s shotgun shell <c>newtonian_force</c>: a shotgun shot pushes this many times harder.</summary>
        public const float ShotgunShotForce = 1.25f;

        /// <summary>
        /// A jetpack's thrust, m/s²: held keys reach walking pace in about half a second and running pace in a little over
        /// one, so it reads as being pushed, not walked. The top speed is the body's own walk or run (owner, 2026-12-20).
        /// </summary>
        public const float JetpackThrust = 3f;

        /// <summary>
        /// The stabilizers, m/s²: with no keys held they bleed the coast off this fast, so the body glides on for a second
        /// or so before it holds still; while thrusting they bleed off any drift sideways to the thrust.
        /// </summary>
        public const float JetpackStabilize = 1.5f;

        public const float MinThrowDeltaV = 1f;
        public const float MaxThrowDeltaV = 2.5f;
        public const float ThrowDeltaVPerKilogram = 1.5f;

        /// <summary>Speed change for the thrower of an item of <paramref name="kilograms"/>: clamp(1 + 1.5 × kg, 1, 2.5) m/s.</summary>
        public static float ThrowDeltaV(float kilograms)
        {
            if (float.IsNaN(kilograms) || kilograms < 0f)
            {
                kilograms = 0f;
            }

            return Mathf.Clamp(MinThrowDeltaV + ThrowDeltaVPerKilogram * kilograms, MinThrowDeltaV, MaxThrowDeltaV);
        }

        /// <summary>The push on the thrower: against the throw's planar heading. Nothing for a throw straight up or down.</summary>
        public static Vector3 ThrowRecoil(Vector3 throwDirection, float kilograms)
        {
            throwDirection.y = 0f;
            if (throwDirection.sqrMagnitude < 0.0001f)
            {
                return Vector3.zero;
            }

            return -throwDirection.normalized * ThrowDeltaV(kilograms);
        }

        /// <summary>
        /// The coast after a float's move: a body that went where it was sent keeps it; one that something stopped keeps
        /// only the part along the way it did go, so it slides along a wall it grazes and comes to rest against one it hits
        /// head on, as /tg/'s drift stops at a wall. <paramref name="intended"/> and <paramref name="moved"/> are this
        /// step's, in metres.
        /// </summary>
        public static Vector3 CoastAfterBlock(Vector3 coast, Vector3 intended, Vector3 moved)
        {
            intended.y = 0f;
            moved.y = 0f;
            coast.y = 0f;
            if (!IsFinite(coast) || !IsFinite(intended) || !IsFinite(moved) || intended.sqrMagnitude < 1e-10f)
            {
                return IsFinite(coast) ? coast : Vector3.zero;
            }

            if (moved.magnitude >= intended.magnitude * 0.9f)
            {
                return coast;
            }

            if (moved.sqrMagnitude < 1e-10f)
            {
                return Vector3.zero;
            }

            Vector3 way = moved.normalized;
            return way * Mathf.Max(0f, Vector3.Dot(coast, way));
        }

        /// <summary>The push on a floating shooter: straight back from the shot along the plane (<see cref="ShotDeltaV"/>).</summary>
        public static Vector3 ShotRecoil(Vector3 shotDirection, bool shotgun)
        {
            shotDirection.y = 0f;
            if (!IsFinite(shotDirection) || shotDirection.sqrMagnitude < 0.0001f)
            {
                return Vector3.zero;
            }

            return -shotDirection.normalized * (ShotDeltaV * (shotgun ? ShotgunShotForce : 1f));
        }

        /// <summary>The coast after an impulse: added on the plane, then capped at <paramref name="maxSpeed"/> (run speed).</summary>
        public static Vector3 AddImpulse(Vector3 coast, Vector3 impulse, float maxSpeed)
        {
            if (!IsFinite(impulse))
            {
                return coast;
            }

            Vector3 next = coast + impulse;
            next.y = 0f;
            return Vector3.ClampMagnitude(next, maxSpeed);
        }

        /// <summary>
        /// One frame of pushing off (R4). Within reach, held keys (<paramref name="inputDirection"/>, world space) push at
        /// <see cref="TractionShare"/> of <paramref name="walkAcceleration"/> up to <paramref name="walkSpeed"/>, without
        /// slowing a faster coast; keys held against the coast slow it. With no keys, or out of reach, the coast carries on
        /// unchanged: nothing rubs a body to a stop in zero gravity (owner, 2026-12-20), only a wall it drifts into
        /// (<see cref="CoastAfterBlock"/>).
        /// </summary>
        public static Vector3 TractionStep(Vector3 coast, Vector3 inputDirection, bool inReach, float walkSpeed,
            float walkAcceleration, float seconds)
        {
            if (!inReach)
            {
                return coast;
            }

            inputDirection.y = 0f;
            if (inputDirection.sqrMagnitude < 0.0001f)
            {
                return coast;
            }

            float cap = Mathf.Max(coast.magnitude, walkSpeed);
            Vector3 next = coast + inputDirection.normalized * (walkAcceleration * TractionShare * seconds);
            next.y = 0f;
            return Vector3.ClampMagnitude(next, cap);
        }

        /// <summary>
        /// One frame of a jetpack on the coast. <paramref name="throttle"/> is where the held keys push, planar, length 0–1.
        /// Held keys accelerate the coast that way at <paramref name="thrust"/> up to <paramref name="topSpeed"/> (scaled by
        /// the throttle), and the stabilizers bleed off any drift sideways to it at <see cref="JetpackStabilize"/>, so a turn
        /// swings round in an arc. No keys: the stabilizers bleed the whole coast off at that rate, a glide to a stop, as
        /// /tg/'s jetpack stabilizers stop a wearer. A coast over the top speed (a blast) is bled down the same way. Momentum
        /// is never thrown away at once.
        /// </summary>
        public static Vector3 JetpackStep(Vector3 coast, Vector3 throttle, float topSpeed, float thrust, float seconds)
        {
            if (!IsFinite(coast) || !IsFinite(throttle) || topSpeed <= 0f || thrust < 0f || float.IsNaN(thrust)
                || float.IsNaN(seconds) || seconds <= 0f)
            {
                return IsFinite(coast) ? new Vector3(coast.x, 0f, coast.z) : Vector3.zero;
            }

            coast.y = 0f;
            throttle.y = 0f;
            float bleed = JetpackStabilize * seconds;
            float amount = Mathf.Min(throttle.magnitude, 1f);
            if (amount < 0.01f)
            {
                return Vector3.MoveTowards(coast, Vector3.zero, bleed);
            }

            Vector3 heading = throttle / throttle.magnitude;
            float along = Vector3.Dot(coast, heading);
            Vector3 sideways = Vector3.MoveTowards(coast - heading * along, Vector3.zero, bleed);
            float cap = topSpeed * amount;
            along = along < cap ? Mathf.Min(along + thrust * seconds, cap) : Mathf.Max(along - bleed, cap);
            return heading * along + sideways;
        }

        /// <summary>
        /// Whether a body that throws while floating is pushed back (<see cref="ThrowRecoil"/>). A jetpack's stabilizers hold
        /// the thrower where they are, as /tg/'s <c>Process_Spacemove</c> does for a wearer with a working jetpack.
        /// </summary>
        public static bool ThrowPushesThrower(bool floating, bool jetpackThrusting) => floating && !jetpackThrusting;

        /// <summary>
        /// Reach means static station geometry (R5): tile objects such as walls, windows, grilles, airlocks, girders,
        /// lattices and floor edges. Draggable tile objects (lockers), items and bodies move, so they don't count.
        /// </summary>
        public static bool CountsAsReach(bool isTileObject, bool isDraggable, bool isItem, bool isBody) =>
            isTileObject && !isDraggable && !isItem && !isBody;

        /// <summary>
        /// A wind or blast knockdown that runs out over open space recovers into Floating (R2, Decision 2); it used to
        /// wait for floor support and so ragdolled forever. Only an unknown map still holds it down.
        /// </summary>
        public static KnockdownRecovery WindKnockdownRecovery(HumanoidSupportState support) => support switch
        {
            HumanoidSupportState.Supported => KnockdownRecovery.StandUp,
            HumanoidSupportState.Unsupported => KnockdownRecovery.Float,
            _ => KnockdownRecovery.Wait,
        };

        /// <summary>While Floating, wind pushes but never knocks down (R3, Decision 3).</summary>
        public static bool WindKnocksDown(float windSpeed, bool knockedDown, bool floating) =>
            !knockedDown && !floating && windSpeed >= AtmosWind.KnockdownSpeed;

        /// <summary>A gust on a body already down keeps it down only while it blows at <see cref="AtmosWind.HoldDownSpeed"/>.</summary>
        public static bool WindHoldsDown(float windSpeed) => windSpeed >= AtmosWind.HoldDownSpeed;

        /// <summary>
        /// Wind on a floating body adds to its coast as air drag (Decision 3): toward the wind's speed, never braking a
        /// body that outruns the air (<see cref="AtmosWind.BodyDragAcceleration"/>).
        /// </summary>
        public static Vector3 FloatingWindImpulse(Vector3 windFelt, Vector3 coast, float seconds) =>
            AtmosWind.BodyDragAcceleration(windFelt, coast) * seconds;

        private static bool IsFinite(Vector3 v) =>
            !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z)
            && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
    }
}
