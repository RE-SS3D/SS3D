using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The numbers and decisions behind pointing (the owner, 2026-12-05: "MMB on anything makes the finger of the selected
    /// hand point to it. Can be cancelled when moving"). A middle click that does not travel points the selected hand's arm
    /// at the spot under the cursor, the index finger out and the others curled, until the body moves, swaps hands, reaches
    /// for something or has held it <see cref="HoldSeconds"/>. Pure, so the owner's input (<c>PointAim</c>), the server's
    /// check (<c>Hands.CmdPoint</c>) and the pose every client draws (<see cref="HumanoidPointGesture"/>) agree and tests
    /// can reach them.
    /// <para>
    /// Two rules, as /tg/ has them: whether the body may point at all (<see cref="CanPoint"/>: the others are told at what),
    /// and whether the arm rises with it (<see cref="CanRaiseArm"/>). /tg/ lets a restrained or armless body point by
    /// other means; here a hurt or busy arm stays down and the line still goes out. Intent plays no part, as in /tg/ (the
    /// owner, 2026-12-10: pointing works in Harm too).
    /// </para>
    /// </summary>
    public static class PointRules
    {
        /// <summary>How long a point holds before the arm comes down by itself, seconds.</summary>
        public const float HoldSeconds = 5f;

        /// <summary>
        /// How long the pointing hand shows on the cursor after a point click, seconds, and how far it tilts (clockwise) at
        /// the middle of that time, degrees (the owner, 2026-12-05: "just appear for half a sec and tween rotate a bit and
        /// go back to normal, it's just a confirmation").
        /// </summary>
        public const float ConfirmSeconds = 0.5f;
        public const float ConfirmTiltDegrees = 20f;

        /// <summary>A middle press that moves the mouse further than this is the camera's drag, not a click, pixels.</summary>
        public const float ClickSlopPixels = 8f;

        /// <summary>The server relays a body's points no more often than this, seconds.</summary>
        public const float MinRepeatSeconds = 0.2f;

        /// <summary>
        /// The owner sends points no more often than this, seconds: a little slower than <see cref="MinRepeatSeconds"/>, so
        /// network jitter that bunches two points together doesn't get the second refused after the owner showed its line.
        /// </summary>
        public const float OwnerRepeatSeconds = 0.25f;

        /// <summary>
        /// Furthest from the eye a point names what it lands on, metres; further off, the line says only that the body points.
        /// The arm still points there. /tg/ names only what is in view; this keeps a client from having the server name
        /// something across the station.
        /// </summary>
        public const float MaxNameMetres = 20f;

        /// <summary>
        /// How far the server lets a named target's colliders be from the pointed spot, metres. The owner's click lands on
        /// the target itself; the slack is a character that walked on between what the owner's screen showed and the server's
        /// copy. A target further off is dropped from the line, so a client cannot have the server name what is elsewhere.
        /// </summary>
        public const float NameSlackMetres = 1.5f;

        /// <summary>Furthest the arm goes across the body, and out and round behind it, from where the chest faces, degrees.</summary>
        public const float MaxAcross = 55f;
        public const float MaxOut = 125f;

        /// <summary>A spot further round than this from the facing counts as behind, which goes to the hand's side, degrees.</summary>
        public const float BehindYaw = 140f;

        /// <summary>
        /// How fast the arm rises and lowers: at the first frequency (Hz) for a spot within <see cref="QuickYaw"/> of the
        /// facing, easing to the second for one behind, where the arm, body and head all have much further to go.
        /// </summary>
        public const float QuickHz = 4.5f;
        public const float BehindHz = 1.8f;
        public const float QuickYaw = 60f;

        /// <summary>Furthest the arm points down and up, degrees.</summary>
        public const float MaxDown = 75f;
        public const float MaxUp = 85f;

        /// <summary>The upper body turns this share of the way to the spot, no further than this, degrees.</summary>
        public const float TorsoShare = 0.35f;
        public const float MaxTorsoTwist = 40f;

        /// <summary>The head turns this share of what the upper body leaves, no further than this, degrees.</summary>
        public const float HeadShare = 0.7f;
        public const float MaxHeadTurn = 55f;

        /// <summary>The head tips toward a spot above or below the eyes by this share of the angle, no further than this, degrees.</summary>
        public const float HeadPitchShare = 0.4f;
        public const float MaxHeadPitch = 20f;

        public const int Thumb = 0;
        public const int Index = 1;
        public const int Middle = 2;
        public const int Ring = 3;
        public const int Little = 4;
        public const int Fingers = 5;
        public const int Joints = 3;

        /// <summary>
        /// How far the thumb swings in to lie along the hand (0 to 1) and how far toward the palm rather than along the
        /// fingers (0 to 1), so the hand does not look like a gun.
        /// </summary>
        public const float ThumbTuck = 0.8f;
        public const float ThumbIntoPalm = 0.35f;

        /// <summary>
        /// How far each joint of each finger curls toward the palm, degrees. The thumb's knuckle joint is moved by
        /// <see cref="ThumbTuck"/> instead, so only its two outer joints flex; the index is straightened to the avatar's open
        /// hand instead of curled.
        /// </summary>
        private static readonly float[][] CurlDegrees =
        {
            new[] { 0f, 15f, 10f },
            new[] { 0f, 0f, 0f },
            new[] { 65f, 85f, 45f },
            new[] { 70f, 88f, 48f },
            new[] { 75f, 90f, 50f },
        };

        /// <summary>+1 for the right hand, -1 for the left: which way is out.</summary>
        public static float SideSign(HandSide side) => side == HandSide.Left ? -1f : 1f;

        /// <summary>Whether a middle press that moved <paramref name="travelPixels"/> from where it went down was a click.</summary>
        public static bool IsClick(float travelPixels) => travelPixels <= ClickSlopPixels;

        /// <summary>
        /// Whether a body may point now, so the others are told at what: it has a hand selected and is on its feet (not
        /// knocked down or Downed: /tg/'s incapacitated).
        /// </summary>
        public static bool CanPoint(bool hasHand, bool onFeet) => hasHand && onFeet;

        /// <summary>
        /// Whether the pointing hand's arm rises: the hand can act (a working arm, not getting up or staggered), the arm is
        /// <paramref name="armFree"/> (no drag, reach, swing, throw, drop's aim or drag's hold has it), and no gun has it
        /// (<paramref name="gunHasArm"/>: one aimed in Harm, or one that takes both hands). When it can't, the point is told
        /// without the arm.
        /// </summary>
        public static bool CanRaiseArm(bool handCanAct, bool armFree, bool gunHasArm) => handCanAct && armFree && !gunHasArm;

        /// <summary>
        /// Whether the server takes a point at <paramref name="now"/>: past the rate limit (<paramref name="nextAllowed"/>),
        /// at a spot inside the station, from the caller's selected hand, and under <see cref="CanPoint"/>
        /// (<paramref name="mayPoint"/>). The owner checks the same before it shows its own line.
        /// </summary>
        public static bool ServerAccepts(float now, float nextAllowed, bool inStation, bool selectedSide, bool mayPoint) =>
            now >= nextAllowed && inStation && selectedSide && mayPoint;

        /// <summary>
        /// Whether a point at <paramref name="point"/> is close enough to <paramref name="eye"/> to name what it lands on:
        /// within <see cref="MaxNameMetres"/>, plus <paramref name="slack"/> on the server for a body that moved on since the
        /// owner clicked.
        /// </summary>
        public static bool IsInNameRange(Vector3 eye, Vector3 point, float slack = 0f)
        {
            float range = MaxNameMetres + Mathf.Max(0f, slack);
            return (point - eye).sqrMagnitude <= range * range;
        }

        /// <summary>Whether the cursor still shows the pointing hand <paramref name="secondsSinceClick"/> after a point click.</summary>
        public static bool IsConfirming(float secondsSinceClick) => secondsSinceClick >= 0f && secondsSinceClick < ConfirmSeconds;

        /// <summary>
        /// How far the cursor's pointing hand is tilted clockwise <paramref name="secondsSinceClick"/> after the click,
        /// degrees: upright, eased round to <see cref="ConfirmTiltDegrees"/> by the middle and eased back by the end, with no
        /// overshoot. 0 outside <see cref="ConfirmSeconds"/>.
        /// </summary>
        public static float ConfirmTilt(float secondsSinceClick)
        {
            if (!IsConfirming(secondsSinceClick))
            {
                return 0f;
            }

            float t = secondsSinceClick / ConfirmSeconds;
            return ConfirmTiltDegrees * (0.5f - (0.5f * Mathf.Cos(2f * Mathf.PI * t)));
        }

        /// <summary>Whether a point that has run <paramref name="elapsed"/> seconds ends: the body moves, cannot point, or time is up.</summary>
        public static bool ShouldStop(float elapsed, bool moving, bool canPoint) => moving || !canPoint || elapsed >= HoldSeconds;

        /// <summary>
        /// The bearing of a spot from the body's facing, degrees, positive to the right: <paramref name="flatToSpot"/> is the
        /// flat vector to it. A spot behind counts as <see cref="BehindYaw"/> round to the hand's side, so it never flips
        /// between sides as the cursor crosses straight back.
        /// </summary>
        public static float Bearing(Vector3 forward, Vector3 flatToSpot, float side)
        {
            flatToSpot.y = 0f;
            if (flatToSpot.sqrMagnitude < 0.01f)
            {
                return 0f;
            }

            float yaw = Vector3.SignedAngle(forward, flatToSpot, Vector3.up);
            return Mathf.Abs(yaw) > BehindYaw ? Mathf.Sign(side) * BehindYaw : yaw;
        }

        /// <summary>How fast the arm goes up to a spot at <paramref name="bearing"/> and comes down from it, Hz.</summary>
        public static float SwingHz(float bearing) =>
            Mathf.Lerp(QuickHz, BehindHz, Mathf.InverseLerp(QuickYaw, BehindYaw, Mathf.Abs(bearing)));

        /// <summary>How far the spine and chest turn toward a spot at <paramref name="bearing"/>, degrees.</summary>
        public static float TorsoTwist(float bearing) => Mathf.Clamp(bearing * TorsoShare, -MaxTorsoTwist, MaxTorsoTwist);

        /// <summary>How far the head turns on top of the upper body's <paramref name="twist"/> toward a spot at <paramref name="bearing"/>, degrees.</summary>
        public static float HeadTurn(float bearing, float twist) => Mathf.Clamp((bearing - twist) * HeadShare, -MaxHeadTurn, MaxHeadTurn);

        /// <summary>The head's tip toward a spot <paramref name="elevation"/> degrees above the eyes (negative below); positive tips it down.</summary>
        public static float HeadPitch(float elevation) => Mathf.Clamp(-elevation * HeadPitchShare, -MaxHeadPitch, MaxHeadPitch);

        /// <summary>
        /// The way the arm points for a spot <paramref name="toSpot"/> from the shoulder, within what an arm comfortably does:
        /// across the body no further than <see cref="MaxAcross"/>, out and round no further than <see cref="MaxOut"/>, and
        /// between <see cref="MaxDown"/> and <see cref="MaxUp"/> degrees. <paramref name="forward"/> is the flat, unit way
        /// the chest faces; <paramref name="side"/> is -1 for the left arm, +1 for the right. Unit.
        /// </summary>
        public static Vector3 ArmDirection(Vector3 toSpot, Vector3 forward, float side)
        {
            float sign = Mathf.Sign(side);
            Vector3 flat = new(toSpot.x, 0f, toSpot.z);
            float pitch = Mathf.Atan2(toSpot.y, flat.magnitude) * Mathf.Rad2Deg;
            float yaw = Bearing(forward, flat, sign);
            float outward = Mathf.Clamp(yaw * sign, -MaxAcross, MaxOut);
            pitch = Mathf.Clamp(pitch, -MaxDown, MaxUp);

            Vector3 level = Quaternion.AngleAxis(outward * sign, Vector3.up) * forward;
            float radians = pitch * Mathf.Deg2Rad;
            return ((level * Mathf.Cos(radians)) + (Vector3.up * Mathf.Sin(radians))).normalized;
        }

        /// <summary>How far joint <paramref name="joint"/> (0 knuckle, 2 tip) of <paramref name="finger"/> curls toward the palm, degrees; 0 for an unknown one.</summary>
        public static float Curl(int finger, int joint) =>
            finger >= 0 && finger < Fingers && joint >= 0 && joint < Joints ? CurlDegrees[finger][joint] : 0f;
    }
}
