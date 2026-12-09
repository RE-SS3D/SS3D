using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The numbers and decisions behind the head following the mouse (the owner, 2026-12-05: "make your head follow the mouse,
    /// if the user holds RMB, on help. this should make you point your flashlight the mouse is too"). Holding the right button
    /// in Help intent turns the head toward the spot under the cursor, and a lit flashlight in hand shines there too. Pure, so
    /// the owner's input (<c>HeadLookAim</c>), the server's relay and the pose every client draws agree and tests can reach them.
    /// </summary>
    public static class HeadLookRules
    {
        /// <summary>
        /// How long the button stays down before it is a look and not a click for the menu, seconds: the one line the menu
        /// (<c>RadialWheelRules.ClickSeconds</c>) and the gun's aim hold (<c>AimHold.HoldSeconds</c>) draw between a click
        /// and a hold. The aim's wait ends on the same frame as the look's, so a press the aim holds never looks
        /// (<see cref="CanLook"/>).
        /// </summary>
        public const float HoldSeconds = 0.2f;

        /// <summary>The owner tells the others where it looks at most this often, seconds, and only once it has moved.</summary>
        public const float SendSeconds = 0.1f;

        /// <summary>A spot closer than this to the last one sent is not sent again, metres.</summary>
        public const float SendMoved = 0.1f;

        /// <summary>The server takes a body's look this often at most, seconds.</summary>
        public const float MinRepeatSeconds = 0.05f;

        /// <summary>
        /// A spot higher than this above the feet is a wall top or a lintel, which says little about where to look: the cursor
        /// is read on the floor instead, metres. Heads and faces stay under it.
        /// </summary>
        public const float MaxHeightAboveFeet = 1.6f;

        /// <summary>
        /// A spot further round than this from where the body faces is behind it, degrees: the head keeps the side it was on
        /// there instead of flipping from one limit to the other as the cursor crosses straight back.
        /// </summary>
        public const float BehindYaw = 155f;

        /// <summary>
        /// How far the cursor may be from where the body faces before the whole body turns after it, degrees (the owner,
        /// 2026-12-05: "if you rotate too much the whole body rotates too"). Inside it the torso and the head do the looking
        /// (<see cref="TorsoTwist"/>, the head's own turn); the torso takes a share of this bearing, so the head is well
        /// short of its own limit when the body starts to follow.
        /// </summary>
        public const float BodyTurnBearing = 55f;

        /// <summary>A cursor nearer the body than this, metres, does not turn it: a bearing that close swings with every pixel.</summary>
        public const float MinBodyTurnDistance = 0.8f;

        /// <summary>
        /// How long the body keeps easing round to a turn it was asked for, seconds. The owner asks again every frame while
        /// the look goes on, so a button let go of mid-turn lets the body settle at the leash instead of stopping dead; a step
        /// taken ends it (the walk's own facing).
        /// </summary>
        public const float BodyTurnHoldSeconds = 0.5f;

        /// <summary>
        /// How far the torso turns toward a cursor at <paramref name="bearing"/> (degrees from the body's facing, positive to
        /// the right): its <paramref name="share"/> of it, no more than <paramref name="maxDegrees"/>. The head takes the rest
        /// (the owner, same day: "can we make the torso rotate a bit").
        /// </summary>
        public static float TorsoTwist(float bearing, float share, float maxDegrees)
        {
            float limit = Mathf.Max(0f, maxDegrees);
            return Mathf.Clamp(bearing * Mathf.Clamp01(share), -limit, limit);
        }

        /// <summary>
        /// How far the whole body turns now for a cursor at <paramref name="bearing"/>, degrees, positive to the right: what
        /// is past <paramref name="leash"/>, so the body follows the cursor like a tether and stops once the cursor is back
        /// inside it. 0 inside the leash.
        /// </summary>
        public static float BodyTurn(float bearing, float leash)
        {
            float excess = Mathf.Abs(bearing) - Mathf.Max(0f, leash);
            return excess > 0f ? Mathf.Sign(bearing) * excess : 0f;
        }

        /// <summary>
        /// Whether the body may turn on the spot for the look: it is not walking (the walk's own facing has it, and the head
        /// and torso look to the side of it) and no stance or throw faces its aim already.
        /// </summary>
        public static bool CanTurnBody(bool moving, bool facesAim) => !moving && !facesAim;

        /// <summary>
        /// <paramref name="yaw"/> (degrees from the body's facing, positive to the right, -180 to 180), with the side the head
        /// looks to kept while the spot is behind: a spot within <see cref="BehindYaw"/> sets <paramref name="side"/> (+1 right,
        /// -1 left), a spot beyond it takes the side already set, so the cursor crossing behind the body does not whip the head
        /// across to the other limit. 0 for <paramref name="side"/> means none yet.
        /// </summary>
        public static float KeepSideBehind(float yaw, ref float side)
        {
            if (Mathf.Abs(yaw) <= BehindYaw || side == 0f)
            {
                side = yaw < 0f ? -1f : 1f;
                return yaw;
            }

            return side * Mathf.Abs(yaw);
        }

        /// <summary>
        /// One step of an angle following its target: it closes <paramref name="rate"/> per second of what is left (exponential),
        /// and never turns faster than <paramref name="maxSpeed"/> degrees a second, so a target that jumps (the cursor going
        /// round the body, a remote body's next spot) is a turn the eye can follow, not a snap.
        /// </summary>
        public static float Follow(float current, float target, float rate, float maxSpeed, float dt)
        {
            float step = (target - current) * (1f - Mathf.Exp(-Mathf.Max(0f, rate) * dt));
            float limit = Mathf.Max(0f, maxSpeed) * dt;
            return current + Mathf.Clamp(step, -limit, limit);
        }

        /// <summary>
        /// Whether the body may look now: Help intent (Harm is combat's, whose aim already turns the head), on its feet, and the
        /// right button not the wielded gun's aim hold (<paramref name="aimHold"/>: <c>AimHold.HoldsButton</c>, pending or
        /// aiming). That hold takes Harm on the frame the look's own wait ends, and nothing orders the two ticks, so the press is
        /// the aim's from the press on: a gun never looks, not even for a frame.
        /// </summary>
        public static bool CanLook(bool helpIntent, bool onFeet, bool aimHold) => helpIntent && onFeet && !aimHold;

        /// <summary>Whether a press held for <paramref name="heldSeconds"/> has become a look.</summary>
        public static bool IsHold(float heldSeconds) => heldSeconds >= HoldSeconds;

        /// <summary>
        /// Whether the owner sends <paramref name="point"/> now: the first one at once, then only after
        /// <see cref="SendSeconds"/> and a move of <see cref="SendMoved"/>.
        /// </summary>
        public static bool ShouldSend(bool sentBefore, float now, float nextSend, Vector3 point, Vector3 sentPoint) =>
            !sentBefore || (now >= nextSend && (point - sentPoint).sqrMagnitude > SendMoved * SendMoved);

        /// <summary>
        /// The spot to look at for a cursor <paramref name="ray"/> that first hit <paramref name="hit"/>: the hit itself, unless
        /// it is higher than <see cref="MaxHeightAboveFeet"/> above <paramref name="feetY"/>, where the ray's crossing of the
        /// floor stands in (and the hit, if the ray never reaches the floor).
        /// </summary>
        public static Vector3 ReadPoint(Ray ray, Vector3 hit, float feetY)
        {
            if (hit.y <= feetY + MaxHeightAboveFeet)
            {
                return hit;
            }

            Plane floor = new(Vector3.up, new Vector3(0f, feetY, 0f));
            return floor.Raycast(ray, out float distance) ? ray.GetPoint(distance) : hit;
        }

        /// <summary>
        /// How far the forearm turns, of an aim that needs the barrel turned <paramref name="totalDegrees"/>: its
        /// <paramref name="share"/>, no more than <paramref name="maxDegrees"/>. The wrist takes the rest, so the arm itself
        /// hardly moves (the owner, same day: "focus on the wrist rotating and the forearm a bit too").
        /// </summary>
        public static float ForearmTurn(float totalDegrees, float share, float maxDegrees) =>
            Mathf.Min(Mathf.Max(0f, totalDegrees) * Mathf.Clamp01(share), Mathf.Max(0f, maxDegrees));

        /// <summary><paramref name="turn"/>, or the same axis turned only <paramref name="maxDegrees"/> when it is more: what a joint can do.</summary>
        public static Quaternion LimitTurn(Quaternion turn, float maxDegrees)
        {
            turn.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f)
            {
                angle -= 360f;
                axis = -axis;
            }

            float limit = Mathf.Max(0f, maxDegrees);
            return Mathf.Abs(angle) <= limit || axis.sqrMagnitude < 1e-8f ? turn : Quaternion.AngleAxis(Mathf.Sign(angle) * limit, axis);
        }

        /// <summary>
        /// The way a held light points while its holder looks at <paramref name="point"/>: from <paramref name="from"/> to it,
        /// turned no further than <paramref name="maxYaw"/> either side of the body's <paramref name="forward"/> (the arm
        /// does not reach back round the body) and kept between <paramref name="maxDown"/> and <paramref name="maxUp"/>
        /// degrees of pitch. Unit; <paramref name="forward"/> when the spot is right at the light.
        /// </summary>
        public static Vector3 LightDirection(Vector3 from, Vector3 point, Vector3 forward, float maxYaw, float maxDown, float maxUp)
        {
            LightAngles(from, point, forward, out float yaw, out float pitch);
            return DirectionAt(forward, Mathf.Clamp(yaw, -maxYaw, maxYaw), Mathf.Clamp(pitch, -maxDown, maxUp));
        }

        /// <summary>
        /// How far round from <paramref name="forward"/> (degrees, positive to the right, -180 to 180) and how far above
        /// level (positive up) <paramref name="point"/> lies from <paramref name="from"/>, unclamped: what a held light's aim
        /// is made of, so it can be smoothed as angles (<see cref="LightAimFollower"/>). Both 0 for a spot right at the light.
        /// </summary>
        public static void LightAngles(Vector3 from, Vector3 point, Vector3 forward, out float yaw, out float pitch)
        {
            Vector3 flatForward = FlatForward(forward);
            Vector3 to = point - from;
            if (to.sqrMagnitude < 1e-4f)
            {
                yaw = 0f;
                pitch = 0f;
                return;
            }

            Vector3 flat = new(to.x, 0f, to.z);
            yaw = flat.sqrMagnitude < 1e-6f ? 0f : Vector3.SignedAngle(flatForward, flat, Vector3.up);
            pitch = Mathf.Atan2(to.y, flat.magnitude) * Mathf.Rad2Deg;
        }

        /// <summary>The unit direction <paramref name="yaw"/> round from the flat <paramref name="forward"/> and <paramref name="pitch"/> above level.</summary>
        public static Vector3 DirectionAt(Vector3 forward, float yaw, float pitch)
        {
            Vector3 level = Quaternion.AngleAxis(yaw, Vector3.up) * FlatForward(forward);
            float radians = pitch * Mathf.Deg2Rad;
            return ((level * Mathf.Cos(radians)) + (Vector3.up * Mathf.Sin(radians))).normalized;
        }

        private static Vector3 FlatForward(Vector3 forward)
        {
            Vector3 flat = new(forward.x, 0f, forward.z);
            return flat.sqrMagnitude < 1e-6f ? Vector3.forward : flat.normalized;
        }

        /// <summary>
        /// One step of a turn following its target, as <see cref="Follow"/> does for an angle: it closes <paramref name="rate"/>
        /// per second of what is left along the short way round, and never turns faster than <paramref name="maxSpeed"/>
        /// degrees a second. A target that jumps to the far side (a wrist turn whose axis flips as the barrel and the spot come
        /// to opposite ends) is a turn at that speed through the middle, not a snap.
        /// </summary>
        public static Quaternion FollowTurn(Quaternion current, Quaternion wanted, float rate, float maxSpeed, float dt)
        {
            float fraction = 1f - Mathf.Exp(-Mathf.Max(0f, rate) * dt);
            Quaternion step = Quaternion.Slerp(current, wanted, fraction);
            return Quaternion.RotateTowards(current, step, Mathf.Max(0f, maxSpeed) * dt);
        }
    }
}
