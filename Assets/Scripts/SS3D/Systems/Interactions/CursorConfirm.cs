using System;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// What the game cursor briefly shows to confirm something the owner just did with it (the owner, 2026-12-08: "when you
    /// pick up the hand shakes a bit and changes to the closed icon before going back to normal, quick things but good
    /// feeling").
    /// </summary>
    public enum CursorConfirm
    {
        /// <summary>Nothing to confirm: the hovers and the reticle decide.</summary>
        None = 0,

        /// <summary>A pickup, a take out of a container or the start of a drag: the closed hand, shaken.</summary>
        Grab = 1,

        /// <summary>A drag let go: the open hand, shaken.</summary>
        Release = 2,

        /// <summary>The held item put down, stored, thrown or dropped where aimed: the placing cross, pressed in.</summary>
        Place = 3,

        /// <summary>A point click: the pointing hand, tilting and coming back (<see cref="PointRules.ConfirmTilt"/>).</summary>
        Point = 4,

        /// <summary>
        /// A click that operates something (<see cref="IUseInteraction"/>: a panel, a door or lid, a lock, a switch): the
        /// pressing finger, jabbing up.
        /// </summary>
        Use = 5,

        /// <summary>A click that starts work with the held tool or material (<see cref="IToolInteraction"/>): the wrench, twisting.</summary>
        Tool = 6,
    }

    /// <summary>A confirmation at one moment: which one, and how its icon is turned and pressed in.</summary>
    public readonly struct CursorConfirmPose
    {
        public CursorConfirmPose(CursorConfirm kind, float tiltDegrees, float press)
        {
            Kind = kind;
            TiltDegrees = tiltDegrees;
            Press = press;
        }

        public CursorConfirm Kind { get; }

        /// <summary>Degrees clockwise the icon is turned.</summary>
        public float TiltDegrees { get; }

        /// <summary>How far in the press is, 0 (the icon as it is) to 1 (<see cref="CursorConfirmRules.PressPixels"/> in).</summary>
        public float Press { get; }

        /// <summary>Whole pixels the press moves the icon now: the cross's quarters toward the hotspot, the finger up.</summary>
        public int PressPixels => Mathf.RoundToInt(Press * CursorConfirmRules.PressPixels);
    }

    /// <summary>The pure half of the cursor's confirmations: which click gets which, and how each moves over its time.</summary>
    public static class CursorConfirmRules
    {
        /// <summary>
        /// The hands' shake, and the wrench's twist: how long, how far it swings at most (clockwise first, degrees) and
        /// how many times it swings both ways. It dies out to upright by the end, so it reads as a wiggle and not a bounce.
        /// </summary>
        public const float ShakeSeconds = 0.3f;
        public const float ShakeDegrees = 14f;
        public const float ShakeCycles = 2f;

        /// <summary>
        /// The press, of the cross and of the pressing finger: how long, how many whole pixels the cross's corner marks
        /// close in or the finger jabs up at the deepest (whole, so the 1 px lines stay crisp) and what share of the time
        /// it takes to get there; the rest eases it back, with no overshoot.
        /// </summary>
        public const float PressSeconds = 0.22f;
        public const int PressPixels = 2;
        public const float PressInShare = 0.25f;

        /// <summary>
        /// The confirmation a click that runs <paramref name="interaction"/> gets: tool work twists the wrench, a verb that
        /// operates its target jabs the finger; otherwise its generic name decides (<see cref="ForInteraction(string)"/>).
        /// </summary>
        public static CursorConfirm ForInteraction(IInteraction interaction) => interaction switch
        {
            null => CursorConfirm.None,
            IToolInteraction => CursorConfirm.Tool,
            IUseInteraction => CursorConfirm.Use,
            _ => ForInteraction(interaction.GetGenericName()),
        };

        /// <summary>
        /// The confirmation a click that runs the interaction named <paramref name="genericName"/> gets: a pickup, a take
        /// out of a container or a drag is a grab; a drop, a store into a container or a disposal is a placing.
        /// </summary>
        public static CursorConfirm ForInteraction(string genericName)
        {
            if (string.IsNullOrEmpty(genericName))
            {
                return CursorConfirm.None;
            }

            if (genericName == "Pickup" || genericName == "Drag" || genericName.StartsWith("TakeFirst:", StringComparison.Ordinal))
            {
                return CursorConfirm.Grab;
            }

            if (genericName == "Drop" || genericName == "Dispose" || genericName.StartsWith("Store:", StringComparison.Ordinal))
            {
                return CursorConfirm.Place;
            }

            return CursorConfirm.None;
        }

        /// <summary>How long <paramref name="kind"/> shows, seconds.</summary>
        public static float Seconds(CursorConfirm kind) => kind switch
        {
            CursorConfirm.Grab => ShakeSeconds,
            CursorConfirm.Release => ShakeSeconds,
            CursorConfirm.Tool => ShakeSeconds,
            CursorConfirm.Place => PressSeconds,
            CursorConfirm.Use => PressSeconds,
            CursorConfirm.Point => PointRules.ConfirmSeconds,
            _ => 0f,
        };

        /// <summary>Whether <paramref name="kind"/> still shows <paramref name="secondsSince"/> after it began.</summary>
        public static bool IsShowing(CursorConfirm kind, float secondsSince) =>
            kind != CursorConfirm.None && secondsSince >= 0f && secondsSince < Seconds(kind);

        /// <summary>
        /// <paramref name="kind"/>'s pose <paramref name="secondsSince"/> after it began, or the empty pose once it is over.
        /// </summary>
        public static CursorConfirmPose Pose(CursorConfirm kind, float secondsSince)
        {
            if (!IsShowing(kind, secondsSince))
            {
                return default;
            }

            float t = secondsSince / Seconds(kind);
            return kind switch
            {
                CursorConfirm.Grab or CursorConfirm.Release or CursorConfirm.Tool => new CursorConfirmPose(kind, Shake(t), 0f),
                CursorConfirm.Place or CursorConfirm.Use => new CursorConfirmPose(kind, 0f, PressAmount(t)),
                _ => new CursorConfirmPose(kind, PointRules.ConfirmTilt(secondsSince), 0f),
            };
        }

        /// <summary>
        /// The newer of two confirmations, each given by how long ago it began; a negative or infinite time is no
        /// confirmation.
        /// </summary>
        public static CursorConfirmPose Newest(CursorConfirm a, float secondsSinceA, CursorConfirm b, float secondsSinceB)
        {
            bool showsA = IsShowing(a, secondsSinceA);
            bool showsB = IsShowing(b, secondsSinceB);
            if (showsA && (!showsB || secondsSinceA <= secondsSinceB))
            {
                return Pose(a, secondsSinceA);
            }

            return showsB ? Pose(b, secondsSinceB) : default;
        }

        /// <summary>The shake's tilt at <paramref name="t"/> (0 to 1 of its time), degrees clockwise.</summary>
        private static float Shake(float t)
        {
            float fade = (1f - t) * (1f - t);
            return ShakeDegrees * fade * Mathf.Sin(2f * Mathf.PI * ShakeCycles * t);
        }

        /// <summary>How far in the press is at <paramref name="t"/> (0 to 1 of its time): quickly to 1, then eased back to 0.</summary>
        private static float PressAmount(float t)
        {
            if (t < PressInShare)
            {
                float down = t / PressInShare;
                return 1f - ((1f - down) * (1f - down));
            }

            float back = (t - PressInShare) / (1f - PressInShare);
            return 1f - (back * back * (3f - (2f * back)));
        }
    }
}
