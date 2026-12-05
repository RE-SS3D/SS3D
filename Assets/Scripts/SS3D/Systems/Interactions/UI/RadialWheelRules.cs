using UnityEngine;

namespace SS3D.Systems.Interactions.UI
{
    /// <summary>What a point on the radial wheel is.</summary>
    public enum RadialWheelRegion
    {
        /// <summary>Off the wheel: a click there dismisses it.</summary>
        Outside = 0,

        /// <summary>The ring's hole, where the held item shows: a click there dismisses it.</summary>
        Hub,

        /// <summary>The band, whose verb is the one in <c>RadialWheelRules.Classify</c>'s <c>verb</c>.</summary>
        Verb,
    }

    /// <summary>
    /// The radial menu's wheel, from the UI bible's <c>#radial</c> specimen: a black ring with the verbs spread evenly round it,
    /// icon over name, and a white wedge turned to the verb under the pointer. The whole band is each verb's button, so what a
    /// point means is the angle it sits at. Pure, so the layout and the clicks are testable without a panel; the view only draws.
    /// </summary>
    public static class RadialWheelRules
    {
        /// <summary>The wheel's diameter, px (<c>--ui-radial-size</c>).</summary>
        public const float Size = 290f;

        /// <summary>The ring's hole, which is the hub, px (<c>--ui-radial-hub-size</c> / 2).</summary>
        public const float HubRadius = 54.5f;

        /// <summary>Where each verb sits: the middle of the band, 34.5 % of the diameter from the centre, px.</summary>
        public const float OrbitRadius = Size * 0.345f;

        /// <summary>The widest the wedge gets, degrees. Fewer than six verbs share the wheel more evenly than they fill it.</summary>
        public const float MaxSpread = 60f;

        /// <summary>
        /// A right press shorter than this is a click, which leaves the menu open; one held this long is the head look
        /// (<c>HeadLookRules.HoldSeconds</c>, which this must stay equal to), which wants the menu gone when the button lets go,
        /// as the hold-to-peek menu was.
        /// </summary>
        public const float ClickSeconds = 0.2f;

        /// <summary>The wedge's width for <paramref name="count"/> verbs: an even share of the wheel, at most <see cref="MaxSpread"/>.</summary>
        public static float Spread(int count) => count <= 0 ? MaxSpread : Mathf.Min(360f / count, MaxSpread);

        /// <summary>Degrees clockwise from straight up that verb <paramref name="index"/> of <paramref name="count"/> sits at.</summary>
        public static float AngleOf(int index, int count) => count <= 0 ? 0f : index * 360f / count;

        /// <summary>
        /// Where verb <paramref name="index"/>'s icon-and-name block is centred, as an offset from the wheel's centre in panel
        /// space (x right, y down).
        /// </summary>
        public static Vector2 PetalOffset(int index, int count)
        {
            float radians = AngleOf(index, count) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(radians), -Mathf.Cos(radians)) * OrbitRadius;
        }

        /// <summary>
        /// What the point <paramref name="offset"/> from the wheel's centre (panel space: x right, y down) is. On the band the
        /// verb is the nearest of the <paramref name="count"/>, each owning an equal slice of the whole circle; otherwise -1.
        /// </summary>
        public static RadialWheelRegion Classify(Vector2 offset, int count, out int verb)
        {
            verb = -1;
            float radius = offset.magnitude;

            // Written so that NaN and infinity (a point read through a wheel that is still scaled to nothing) land outside too.
            if (!(radius <= Size * 0.5f))
            {
                return RadialWheelRegion.Outside;
            }

            if (radius < HubRadius || count <= 0)
            {
                return RadialWheelRegion.Hub;
            }

            // Clockwise from straight up, as the verbs are laid out.
            float angle = (Mathf.Atan2(offset.x, -offset.y) * Mathf.Rad2Deg + 360f) % 360f;
            float slice = 360f / count;
            verb = Mathf.FloorToInt((angle / slice) + 0.5f) % count;
            return RadialWheelRegion.Verb;
        }

        /// <summary>
        /// The angle to turn the wedge to so it reaches <paramref name="target"/> the short way round from where it is:
        /// <paramref name="current"/> plus the smallest turn, so a turn through straight up doesn't spin the long way.
        /// </summary>
        public static float TurnTo(float current, float target)
        {
            float delta = (((target - current) % 360f) + 540f) % 360f - 180f;
            return current + delta;
        }

        /// <summary>
        /// Whether the menu stays open when the right button lets go, <paramref name="heldSeconds"/> after it opened it. A click
        /// (a quick press and release) leaves the menu to be picked from; a longer hold was the look, and ends with it.
        /// </summary>
        public static bool StaysOpenOnRelease(float heldSeconds) => heldSeconds < ClickSeconds;
    }
}
