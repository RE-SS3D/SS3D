using UnityEngine;

namespace SS3D.Systems.Interactions.UI
{
    /// <summary>
    /// The radial menu's wheel, from the UI bible's <c>#radial</c> specimen: a black ring with the verbs spread evenly round it,
    /// icon over name, and a white wedge turned to the verb the pointer points at. Which verb that is comes from the angle the
    /// pointer sits at from the wheel's centre and nothing else (owner request 2026-12-05), so the pointer can be as far from the
    /// ring as it likes. The hub, the ring's hole, points at none, and so does a direction more than <see cref="PickReach"/> away
    /// from every verb (owner, 2026-12-25: a lone verb at the top was lit with the pointer below the wheel). Pure, so the layout
    /// and the picking are testable without a panel; the view only draws.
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
        /// How far off a verb, degrees either way, the pointer still picks it. Three verbs or more cover the whole circle with it;
        /// one or two leave the directions nothing is drawn in empty.
        /// </summary>
        public const float PickReach = 60f;

        /// <summary>
        /// How far the pointer has to have moved since the menu opened for a release to pick, px: as far as from the centre to the
        /// ring. A wheel pushed in from a screen edge opens with the pointer on its ring already, and holding the button also turns
        /// the head, so a small look there would run whatever verb it ended on.
        /// </summary>
        public const float ReleaseTravel = HubRadius;

        /// <summary>
        /// A right press shorter than this is a click, which leaves the menu open; one held this long is a hold
        /// (<c>HeadLookRules.HoldSeconds</c>, which this must stay equal to), which ends the menu when the button lets go: with
        /// the verb under the pointer, or with nothing.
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
        /// The verb the point <paramref name="offset"/> from the wheel's centre (panel space: x right, y down) points at: the
        /// nearest of the <paramref name="count"/> by angle, if it is within <see cref="PickReach"/>. How far out the point is does
        /// not matter, past the hub; the hub (and a wheel with no verbs) points at none.
        /// </summary>
        /// <returns>The verb's index, or -1 for none.</returns>
        public static int VerbAt(Vector2 offset, int count)
        {
            float radius = offset.magnitude;

            // Written so that NaN and infinity (a point read through a wheel that is still scaled to nothing) point at none too.
            if (count <= 0 || !(radius >= HubRadius) || float.IsInfinity(radius))
            {
                return -1;
            }

            // Clockwise from straight up, as the verbs are laid out.
            float angle = (Mathf.Atan2(offset.x, -offset.y) * Mathf.Rad2Deg + 360f) % 360f;
            float slice = 360f / count;
            int nearest = Mathf.FloorToInt((angle / slice) + 0.5f);

            // The slack is for three verbs: their slices end exactly at the reach, and rounding must not open a gap there.
            return Mathf.Abs(angle - (nearest * slice)) <= PickReach + 0.01f ? nearest % count : -1;
        }

        /// <summary>
        /// The verb a held right button picks by letting go at <paramref name="offset"/> from the wheel's centre, having opened the
        /// wheel at <paramref name="openedAt"/>: the one pointed at, but only on the ring itself. Further out the pointer is
        /// looking somewhere, not at the menu.
        /// </summary>
        /// <returns>The verb's index, or -1 for none.</returns>
        public static int VerbReleasedOn(Vector2 offset, Vector2 openedAt, int count)
        {
            bool onRing = offset.magnitude <= Size * 0.5f;
            return onRing && Vector2.Distance(offset, openedAt) >= ReleaseTravel ? VerbAt(offset, count) : -1;
        }

        /// <summary>
        /// Whether the menu stays open when the right button lets go, <paramref name="heldSeconds"/> after it opened it. A click
        /// (a quick press and release) leaves the menu to be picked from; a longer hold picks what it lets go on, and ends with it.
        /// </summary>
        public static bool StaysOpenOnRelease(float heldSeconds) => heldSeconds < ClickSeconds;
    }
}
