namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// How a hand holds an item: Eiko's hold guide (Modeler's Kit 1.4, "Hold Positions"), as Space Station 3D Deluxe
    /// plays it. <see cref="Auto"/> lets <see cref="HoldStyles"/> pick one from the item; <see cref="None"/> leaves the
    /// arm to the other animation (weapons keep their own stance poses).
    /// </summary>
    public enum HoldStyle : byte
    {
        Auto = 0,
        None = 1,
        /// <summary>Hangs at the side from a top grab point (toolboxes, medkits, gas tanks, sheets, tiles, backpacks, vests, and anything small with no business end).</summary>
        Briefcase = 2,
        /// <summary>A briefcase hold whose weight sits forward of the handle: the pistols, by the grip.</summary>
        BriefcaseFrontHeavy = 3,
        /// <summary>A briefcase hold whose weight sits behind the handle. No item uses it yet.</summary>
        BriefcaseBackHeavy = 4,
        /// <summary>Upright in the fist, forearm raised: things with a business end (tools, knives, batons, the taser) or holding a fluid (cans, mugs, the emergency oxygen tank).</summary>
        Soda = 5,
        /// <summary>Flat on the palm (trays, pizza boxes). No item uses it yet.</summary>
        Platter = 6,
        /// <summary>On edge against the hip: bulky items not in the table. None today; backpacks and vests hang at the side instead.</summary>
        Underarm = 7,
        /// <summary>Under the arm, held wide: huge items.</summary>
        HugeUnderarm = 8,
        /// <summary>Over the shoulder, sloping back (rods, planks, logs, light tubes, rifles).</summary>
        ShoulderCarry = 9,
        /// <summary>Upright in front (mops, brooms, candles). No item uses it yet, and the guide poses only the holding arm.</summary>
        Candle = 10,
        /// <summary>
        /// The Soda arm with the thumb and index brought together in a pinch, the hold bone between their tips (X from the
        /// index tip to the thumb tip), for paper held by its bottom edge. SS3D's own, not from the blend.
        /// </summary>
        Pinch = 11,
        /// <summary>
        /// Against the chest, resting on the forearms (big parcels). The other arm goes under it too while its hand is empty
        /// (<see cref="HoldAnimation.TakesBothArms"/>). SS3D's own, not from the blend.
        /// </summary>
        FrontCarry = 12,
    }

    /// <summary>The hold guide's poses for <see cref="HoldStyle"/>, by name.</summary>
    public static class HoldAnimation
    {
        /// <summary>Seconds to blend from one hold, or from no hold, into another.</summary>
        public const float BlendSeconds = 0.2f;

        /// <summary>The hold's display name.</summary>
        public static string StateName(HoldStyle style) => style switch
        {
            HoldStyle.Briefcase => "Briefcase",
            HoldStyle.BriefcaseFrontHeavy => "Briefcase Front Heavy",
            HoldStyle.BriefcaseBackHeavy => "Briefcase Back Heavy",
            HoldStyle.Soda => "Soda",
            HoldStyle.Platter => "Platter",
            HoldStyle.Underarm => "Underarm",
            HoldStyle.HugeUnderarm => "Huge Underarm",
            HoldStyle.ShoulderCarry => "Shoulder Carry",
            HoldStyle.Candle => "Candle",
            HoldStyle.Pinch => "Pinch",
            HoldStyle.FrontCarry => "Front Carry",
            _ => null,
        };

        /// <summary>Every hold with a pose.</summary>
        public static readonly HoldStyle[] Posed =
        {
            HoldStyle.Briefcase, HoldStyle.BriefcaseFrontHeavy, HoldStyle.BriefcaseBackHeavy, HoldStyle.Soda,
            HoldStyle.Platter, HoldStyle.Underarm, HoldStyle.HugeUnderarm, HoldStyle.ShoulderCarry, HoldStyle.Candle,
            HoldStyle.Pinch, HoldStyle.FrontCarry,
        };

        /// <summary>The other arm takes this hold too, mirrored, while its hand is empty.</summary>
        public static bool TakesBothArms(HoldStyle style) => style == HoldStyle.FrontCarry;
    }
}
