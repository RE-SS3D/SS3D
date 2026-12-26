using System.Collections.Generic;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>
    /// How hard gas jetting out of a hole pushes the vessel (design/atmospherics.md, Punctures push). It follows the pressure
    /// inside over the room's, so a push fades as the vessel empties. A handheld one flies as a loose body and turns by how far
    /// the hole's line passes its centre of mass; a canister only slides along the deck.
    /// </summary>
    public static class PunctureThrust
    {
        /// <summary>Thrust of one hole per kPa over the room's pressure: about a 9 cm² hole.</summary>
        public const float NewtonsPerKpa = 0.9f;

        /// <summary>The most a handheld vessel accelerates (m/s²), approached and never reached, so more pressure always pushes harder.</summary>
        public const float AccelerationLimit = 108f;

        /// <summary>A handheld vessel's jet no longer speeds it up past this (m/s).</summary>
        public const float MaxFlightSpeed = 16f;

        /// <summary>Turn (rad/s²) per m/s² of push and metre of lever, and how fast the air stops the turning (per second).</summary>
        public const float SpinPerLever = 5.2f;
        public const float SpinDamping = 4f;

        /// <summary>The fastest a holed vessel turns (rad/s). Unity stops any body at 7 unless told otherwise.</summary>
        public const float MaxSpin = 9.1f;

        /// <summary>How steeply a vessel under gravity climbs on its jet (1 is 45°), and the turn per m/s² of push that does it.</summary>
        public const float ClimbSlope = 0.8f;
        public const float TipPerPush = 6f;

        /// <summary>A push this far off the centre of mass (m) is left to spin its vessel: <see cref="Tip"/> would stop the spin.</summary>
        public const float FreeSpinLever = 0.05f;

        /// <summary>
        /// A jet strong enough to lift its vessel that moves it slower than this (m/s) for this many physics steps is holding it
        /// against a wall: it kicks off at this speed (m/s), spinning (rad/s), and coasts for some
        /// steps so the jet points another way before it pushes again.
        /// </summary>
        public const float StallSpeed = 0.4f;
        public const int StallSteps = 8;
        public const int CoastSteps = 12;
        public const float KickSpeed = 3f;
        public const float KickSpin = 20f;

        /// <summary>Atmospheres over the room's that it takes to overcome a canister's grip on the floor.</summary>
        public const float SlideGripAtmospheres = 10f;

        /// <summary>A canister's slide (m/s) per atmosphere past its grip: 1.7 for a full one with one hole.</summary>
        public const float SlideSpeedPerAtmosphere = 0.05f;
        public const float MaxSlideSpeed = 2.5f;

        /// <summary>A flying vessel's middle stays this far under the lowest wall top (m), so it can't come to lie on a wall.</summary>
        public const float WallTopClearance = 0.1f;

        /// <summary>How far short of a wall a step ends (m), so the vessel touches it on the next.</summary>
        public const float WallGap = 0.01f;

        private const float MinKilograms = 0.1f;

        /// <summary>Acceleration (m/s²) from <paramref name="holes"/> holes all pushing one way.</summary>
        public static float Acceleration(float gaugeKpa, int holes, float kilograms)
        {
            if (gaugeKpa <= 0f || holes <= 0)
                return 0f;

            float raw = gaugeKpa * NewtonsPerKpa * holes / Mathf.Max(MinKilograms, kilograms);
            return AccelerationLimit * raw / (AccelerationLimit + raw);
        }

        /// <summary>
        /// The push (m/s²) and turn (rad/s²) on a loose vessel now. Each hole pushes against its normal, and off the centre
        /// of mass it turns the vessel too.
        /// </summary>
        public static void Flight(IReadOnlyList<CanisterHole> holes, Transform vessel, Vector3 centreOfMass, float gaugeKpa,
            float kilograms, out Vector3 push, out Vector3 turn)
        {
            push = Vector3.zero;
            turn = Vector3.zero;
            int count = holes.Count;
            float each = count > 0 ? Acceleration(gaugeKpa, count, kilograms) / count : 0f;
            if (each <= 0f)
                return;

            for (int i = 0; i < count; i++)
            {
                Vector3 one = vessel.TransformDirection(holes[i].LocalNormal) * -each;
                push += one;
                turn += Vector3.Cross(vessel.TransformPoint(holes[i].LocalPoint) - centreOfMass, one) * SpinPerLever;
            }
        }

        /// <summary>
        /// How much of <see cref="Tip"/> a vessel gets: all of it for a push through the centre of mass, none from
        /// <see cref="FreeSpinLever"/> out. A spinning jet never points one way long enough to pin its vessel.
        /// </summary>
        public static float TipShare(Vector3 push, Vector3 turn)
        {
            float free = push.magnitude * SpinPerLever * FreeSpinLever;
            return free > 0f ? Mathf.Clamp01(1f - (turn.magnitude / free)) : 0f;
        }

        /// <summary>
        /// The turn (rad/s²) that tips a vessel under gravity until its <paramref name="push"/> runs along the deck and a little
        /// up. Without it a tank topples hole up and its own jet pins it there.
        /// </summary>
        public static Vector3 Tip(Vector3 push, Vector3 sideways)
        {
            float size = push.magnitude;
            if (size <= 0f)
                return Vector3.zero;

            Vector3 way = push / size;
            Vector3 flat = new(way.x, 0f, way.z);
            if (way.y >= ClimbSlope * flat.magnitude && way.y >= 0f)
                return Vector3.zero;

            // Straight down has no way along the deck of its own.
            if (flat.sqrMagnitude < 0.0001f)
                flat = Vector3.ProjectOnPlane(sideways, Vector3.up);

            flat = flat.sqrMagnitude < 0.0001f ? Vector3.forward : flat.normalized;
            return Vector3.Cross(way, (flat + (Vector3.up * ClimbSlope)).normalized) * (size * TipPerPush);
        }

        /// <summary>
        /// <paramref name="push"/> less what would take the vessel past <see cref="MaxFlightSpeed"/> or over the wall tops into the
        /// next room. Under gravity it always lifts, off the floor's grip and free to tip
        /// (<see cref="Tip"/>); with no <paramref name="gravity"/> it stays in the plane of the deck.
        /// </summary>
        public static Vector3 Limit(Vector3 push, Vector3 position, Vector3 velocity, bool gravity)
        {
            float size = push.magnitude;
            if (size <= 0f)
                return push;

            push *= Mathf.Clamp01(1f - (Vector3.Dot(velocity, push / size) / MaxFlightSpeed));
            bool atTop = position.y >= StationBounds.LowWallTop - WallTopClearance
                || UnderWallTops(position, velocity).y < velocity.y;
            push.y = gravity && !atTop ? Mathf.Max(Mathf.Abs(push.y), ClimbSlope * new Vector2(push.x, push.z).magnitude) : 0f;

            return push;
        }

        /// <summary>
        /// <paramref name="velocity"/> less any climb that would carry a vessel whose centre of mass is at <paramref name="middle"/>
        /// over the walls. The ceiling is half a metre above them, room enough to lie on one, and a bounce or a tumble throws a
        /// vessel up as well as its jet does.
        /// </summary>
        public static Vector3 UnderWallTops(Vector3 middle, Vector3 velocity) =>
            StationBounds.UnderWallTops(middle, velocity, Physics.gravity, WallTopClearance);

        /// <summary>
        /// The change of <paramref name="velocity"/> (m/s) that ends a physics step just short of the surface
        /// <paramref name="distance"/> ahead; the speed along it stays. The step was swept at <paramref name="swept"/>,
        /// <paramref name="step"/> metres long. A floor or a wall is several colliders: what one of them already took off
        /// <paramref name="velocity"/> isn't taken again for the next, which would throw the vessel back.
        /// </summary>
        public static Vector3 Brake(Vector3 velocity, Vector3 swept, Vector3 normal, float distance, float step)
        {
            float allowed = Mathf.Max(0f, -Vector3.Dot(swept, normal)) * Mathf.Clamp01((distance - WallGap) / step);
            return normal * Mathf.Max(0f, -Vector3.Dot(velocity, normal) - allowed);
        }

        /// <summary>Whether a strong <paramref name="push"/> gets the vessel nowhere. A weak one just lets it come to rest.</summary>
        public static bool IsStalled(Vector3 push, Vector3 velocity) =>
            push.sqrMagnitude > Physics.gravity.sqrMagnitude && velocity.sqrMagnitude < StallSpeed * StallSpeed;

        /// <summary>The velocity (m/s) and spin (rad/s) a stalled vessel comes off the wall with.</summary>
        public static void Kick(Vector3 push, out Vector3 back, out Vector3 spin)
        {
            back = -new Vector3(push.x, 0f, push.z).normalized * KickSpeed;
            spin = Vector3.up * KickSpin;
        }

        /// <summary>The speed and way (flat, m/s) a canister's holes slide it at; zero once the push no longer beats its grip.</summary>
        public static Vector3 SlideVelocity(IReadOnlyList<CanisterHole> holes, Transform vessel, float gaugeKpa)
        {
            Vector3 way = Vector3.zero;
            for (int i = 0; i < holes.Count; i++)
                way -= vessel.TransformDirection(holes[i].LocalNormal);

            way.y = 0f;
            float along = way.magnitude;
            float past = (Mathf.Max(0f, gaugeKpa) / AtmosConstants.StandardPressure * along) - SlideGripAtmospheres;
            return past > 0f ? way / along * Mathf.Min(MaxSlideSpeed, past * SlideSpeedPerAtmosphere) : Vector3.zero;
        }
    }
}
