namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The look of a supply crate, picked by its pack (as tgstation's supply packs name a crate type). Each style
    /// is one of Eiko's crate models (<c>Crates.fbx</c>, <c>Tools/export_cargo.py</c>), in a large and a small size.
    /// </summary>
    public enum SupplyCrateStyle
    {
        Plain = 0,
        Engineering,
        Electrical,
        Freezer,
        Hydroponics,
        Medical,
        Oxygen,
        Personal,
        Plasma,
        Radiation,
        Science,
        Security,
        Weapons,
        Wooden,
    }

    /// <summary>Which crate model a pack ships in. Auto picks large for a pack of more than <see cref="SupplyCrateStyles.SmallCrateItems"/> items.</summary>
    public enum SupplyCrateSize
    {
        Auto = 0,
        Small,
        Large,
    }

    /// <summary>The rules each crate style brings with it.</summary>
    public static class SupplyCrateStyles
    {
        /// <summary>The most items an Auto-sized pack ships in a small crate.</summary>
        public const int SmallCrateItems = 6;

        /// <summary>
        /// Styles whose lid always carries the ID lock and its lights (Eiko's Personal, Plasma, Security and Weapons
        /// lids). A pack in one of them always ships locked.
        /// </summary>
        public static bool AlwaysSecure(SupplyCrateStyle style) =>
            style is SupplyCrateStyle.Personal or SupplyCrateStyle.Plasma or SupplyCrateStyle.Security or SupplyCrateStyle.Weapons;

        /// <summary>A wooden crate is nailed shut and pried open with a crowbar (tgstation's large crate). It never takes an ID lock.</summary>
        public static bool NeedsCrowbar(SupplyCrateStyle style) => style == SupplyCrateStyle.Wooden;

        public static bool CanBeSecure(SupplyCrateStyle style) => style != SupplyCrateStyle.Wooden;

        public static bool IsLarge(SupplyCrateSize size, int itemCount) =>
            size == SupplyCrateSize.Large || (size == SupplyCrateSize.Auto && itemCount > SmallCrateItems);
    }
}
