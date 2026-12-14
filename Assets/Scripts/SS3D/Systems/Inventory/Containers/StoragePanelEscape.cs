namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// While a storage panel is open, Escape closes it before the Escape menu opens (owner, 2026-12-14). The panels are
    /// a UI assembly the menu does not reference, so the panel side sets the claim here and the menu reads it, as it
    /// reads <see cref="DropAim.ClaimsEscape"/>.
    /// </summary>
    public static class StoragePanelEscape
    {
        /// <summary>
        /// A storage panel was open at the end of the last frame and nothing above it took Escape. The menu's Escape
        /// action fires before this frame's Update, so both sides read the same value.
        /// </summary>
        public static bool ClaimsEscape { get; set; }
    }
}
