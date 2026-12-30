using System.Collections.Generic;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>Why a body may not climb (<see cref="ClimbRules.Check"/>).</summary>
    public enum ClimbRefusal : byte
    {
        /// <summary>It may.</summary>
        None = 0,

        /// <summary>It isn't on its feet: Downed, knocked down, stunned, seated or dead.</summary>
        NotStanding,

        /// <summary>It floats: nothing lifts a weightless body off the deck's height (gravity.md §2).</summary>
        Floating,

        /// <summary>It drags someone or something, is dragged or held, or carries a machine in both hands.</summary>
        Busy,
    }

    /// <summary>What <see cref="ClimbRules.Check"/> asks about a body.</summary>
    public struct ClimbingBody
    {
        public BodyState State;

        /// <summary>It floats, so not under magboots that grip (<see cref="BodyAnimationSnapshot.IsFloating"/>).</summary>
        public bool Floats;

        public bool Drags;

        /// <summary>Someone drags or holds it.</summary>
        public bool IsDragged;

        public bool CarriesMachine;
    }

    /// <summary>
    /// The rules for climbing onto furniture (catalog U45; /tg/ <c>/datum/element/climbable</c>) and for standing on it, pure so
    /// EditMode can test them. Heights are metres above the deck. The station is one deck (vision.md §3), so height must never
    /// get a body, a shot or a throw over a wall.
    /// </summary>
    public static class ClimbRules
    {
        /// <summary>What a body steps up without climbing: its CharacterController's step offset.</summary>
        public const float StepHeight = 0.3f;

        /// <summary>
        /// The highest top a body may stand on. Without it the furniture is a staircase: from a table (0.75) onto a disposal bin
        /// (0.99), an SMES (1.18), a console, a locker (1.72) and a wall (2).
        /// </summary>
        public const float HighestStand = 0.9f;

        /// <summary>/tg/: climbing takes twice as long without the hands (<c>TRAIT_HANDS_BLOCKED</c>, cuffed).</summary>
        public const float HandsBlockedFactor = 2f;

        /// <summary>How far from the edge a climber's root stands: its capsule's 0.25 m, and a little so it touches nothing.</summary>
        public const float StandOff = 0.34f;

        /// <summary>
        /// How far from the edge a body may begin, metres: within a step of the furniture (/tg/: the tile next to it), so the body
        /// closes in on it rather than flies to it.
        /// </summary>
        public const float Reach = 0.95f;

        /// <summary>How close to the corner of a side a climber's middle comes, metres, so both hands have edge to hold.</summary>
        public const float HandRoom = 0.22f;

        /// <summary>Two landing spots closer than this, metres, are one.</summary>
        private const float SameSpot = 0.01f;

        /// <summary>Whether <paramref name="body"/> may climb, and if not, why. Full hands, a limp and exhaustion don't stop it.</summary>
        public static ClimbRefusal Check(in ClimbingBody body)
        {
            if (body.State != BodyState.Locomotion)
            {
                return ClimbRefusal.NotStanding;
            }

            if (body.Floats)
            {
                return ClimbRefusal.Floating;
            }

            return body.Drags || body.IsDragged || body.CarriesMachine ? ClimbRefusal.Busy : ClimbRefusal.None;
        }

        /// <summary>How long a climb of <paramref name="seconds"/> takes this body.</summary>
        public static float Seconds(float seconds, bool handsBlocked) => handsBlocked ? seconds * HandsBlockedFactor : seconds;

        /// <summary>Whether a flat top at <paramref name="top"/> is one to climb onto: too high to step up, low enough to stand on.</summary>
        public static bool IsClimbHeight(float top) => top > StepHeight && top <= HighestStand;

        /// <summary>
        /// How far up a body whose feet are at <paramref name="feet"/> may step. On the floor, and on what it steps onto from there,
        /// a step; higher, only as far as <see cref="HighestStand"/>. It reads the height alone, so the owner's predicted step and
        /// the server's agree.
        /// </summary>
        public static float StepOffset(float feet) =>
            IsOffFloor(feet) ? Mathf.Clamp(HighestStand - feet, 0f, StepHeight) : StepHeight;

        /// <summary>
        /// Feet more than a step above the deck stand on something, out of what lies on the floor: wet floors don't slip them,
        /// pools don't slow them and stains don't reach their soles (/tg/ tables' <c>turf_traits</c>).
        /// </summary>
        public static bool IsOffFloor(float feet) => feet > StepHeight;

        /// <summary>
        /// Where a shot starts: never higher than <paramref name="floorEyeHeight"/>, the height it starts from on the floor, so a
        /// table shoots over nothing the floor doesn't.
        /// </summary>
        public static Vector3 ShotOrigin(Vector3 eye, float floorEyeHeight) => NoHigherThan(eye, floorEyeHeight);

        /// <summary>
        /// Where a throw leaves the hand: never higher than <paramref name="floorReleaseHeight"/>, the height it leaves from on the
        /// floor, so a table throws over nothing the floor doesn't.
        /// </summary>
        public static Vector3 ThrowRelease(Vector3 release, float floorReleaseHeight) => NoHigherThan(release, floorReleaseHeight);

        /// <summary>
        /// The spots on a top to try to stand on, nearest the body first, in the top's own plane (its centre at zero, its sides
        /// along x and y): the nearest point, the middle, the corners and the middles of the sides, all kept
        /// <paramref name="inset"/> in from the edges. The caller takes the first with room for a standing body.
        /// </summary>
        /// <param name="body">Where the body stands, in the top's plane.</param>
        /// <param name="halfSize">Half the top's width and depth.</param>
        /// <param name="inset">The body's radius. A top narrower than the body is stood on in the middle.</param>
        /// <param name="spots">Cleared and filled.</param>
        public static void LandingSpots(Vector2 body, Vector2 halfSize, float inset, List<Vector2> spots)
        {
            spots.Clear();
            float x = Mathf.Max(0f, halfSize.x - inset);
            float y = Mathf.Max(0f, halfSize.y - inset);
            spots.Add(new Vector2(Mathf.Clamp(body.x, -x, x), Mathf.Clamp(body.y, -y, y)));
            for (int column = -1; column <= 1; column++)
            {
                for (int row = -1; row <= 1; row++)
                {
                    AddSpot(spots, new Vector2(column * x, row * y));
                }
            }

            spots.Sort((a, b) => (a - body).sqrMagnitude.CompareTo((b - body).sqrMagnitude));
        }

        /// <summary>
        /// The point on the edge of a top nearest <paramref name="body"/>, all in the top's own plane, on the side the body is
        /// furthest over (the other of the two with <paramref name="otherSide"/>), and the way out from that side. It keeps
        /// <see cref="HandRoom"/> from the corners.
        /// </summary>
        public static Vector2 NearestEdge(Vector2 body, Vector2 halfSize, out Vector2 outward, bool otherSide = false)
        {
            float overX = Mathf.Abs(body.x) - halfSize.x;
            float overY = Mathf.Abs(body.y) - halfSize.y;
            float alongX = Mathf.Max(0f, halfSize.x - HandRoom);
            float alongY = Mathf.Max(0f, halfSize.y - HandRoom);
            if (overX >= overY != otherSide)
            {
                float side = body.x < 0f ? -1f : 1f;
                outward = new Vector2(side, 0f);
                return new Vector2(side * halfSize.x, Mathf.Clamp(body.y, -alongY, alongY));
            }

            float end = body.y < 0f ? -1f : 1f;
            outward = new Vector2(0f, end);
            return new Vector2(Mathf.Clamp(body.x, -alongX, alongX), end * halfSize.y);
        }

        /// <summary>Whether a body at <paramref name="body"/>, in the top's plane, is close enough to its edge to climb.</summary>
        public static bool IsInReach(Vector2 body, Vector2 halfSize)
        {
            Vector2 over = new(Mathf.Max(0f, Mathf.Abs(body.x) - halfSize.x), Mathf.Max(0f, Mathf.Abs(body.y) - halfSize.y));
            return over.sqrMagnitude <= Reach * Reach;
        }

        private static Vector3 NoHigherThan(Vector3 point, float height)
        {
            point.y = Mathf.Min(point.y, StationBounds.DeckHeight + height);
            return point;
        }

        private static void AddSpot(List<Vector2> spots, Vector2 spot)
        {
            foreach (Vector2 other in spots)
            {
                if ((other - spot).sqrMagnitude < SameSpot * SameSpot)
                {
                    return;
                }
            }

            spots.Add(spot);
        }
    }
}
