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
        /// <summary>Hangs at the side from its handle (toolboxes, medkits, bags).</summary>
        Briefcase = 2,
        /// <summary>A briefcase hold whose weight sits forward of the handle (an extinguisher).</summary>
        BriefcaseFrontHeavy = 3,
        /// <summary>A briefcase hold whose weight sits behind the handle (a gas tank).</summary>
        BriefcaseBackHeavy = 4,
        /// <summary>Upright in the fist, forearm raised (cans, cups, small things).</summary>
        Soda = 5,
        /// <summary>Flat on the palm (trays, pizza boxes).</summary>
        Platter = 6,
        /// <summary>On edge against the hip (papers, books, boxes).</summary>
        Underarm = 7,
        /// <summary>Under the arm, held wide (sheets, tiles, signs).</summary>
        HugeUnderarm = 8,
        /// <summary>Over the shoulder, sloping back (axes, rods, long tools).</summary>
        ShoulderCarry = 9,
        /// <summary>Upright in front with both hands (mops, brooms, candles).</summary>
        Candle = 10,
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
            _ => null,
        };

        /// <summary>Holds that take both hands: the other hand grips the item too.</summary>
        public static bool IsTwoHanded(HoldStyle style) => style == HoldStyle.Candle;

        /// <summary>Every hold with a pose.</summary>
        public static readonly HoldStyle[] Posed =
        {
            HoldStyle.Briefcase, HoldStyle.BriefcaseFrontHeavy, HoldStyle.BriefcaseBackHeavy, HoldStyle.Soda,
            HoldStyle.Platter, HoldStyle.Underarm, HoldStyle.HugeUnderarm, HoldStyle.ShoulderCarry, HoldStyle.Candle,
        };
    }
}
