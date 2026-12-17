namespace SS3D.UI.Shell.Hud
{
    /// <summary>
    /// The in-round HUD's elements that <see cref="HudSettings"/> scales. The order is also <see cref="HudLayout"/>'s
    /// placing order: after the anchored ones, an element earlier in the list keeps its place and a later one moves.
    /// </summary>
    public enum HudElement
    {
        Hands = 0,
        Intent = 1,
        Equipment = 2,
        Vitals = 3,
        Alerts = 4,
        AbilityBar = 5,
        OocColumn = 6,
        RadioFeed = 7,
        StoragePanels = 8,
    }

    /// <summary>How <see cref="HudLayout"/> treats an element that overlaps another.</summary>
    public enum HudPush
    {
        /// <summary>Left out: neither moved nor in anyone's way (the radio cards, which come and go).</summary>
        None = 0,

        /// <summary>Never moves; the others move off it.</summary>
        Anchored = 1,

        /// <summary>Moves up off what it overlaps, or down when up has no room on screen.</summary>
        Up = 2,

        /// <summary>Moves down off what it overlaps, or up when down has no room on screen.</summary>
        Down = 3,

        /// <summary>Moves left off what it overlaps, or right when left has no room on screen.</summary>
        Left = 4,

        /// <summary>Moves right off what it overlaps, or left when right has no room on screen.</summary>
        Right = 5,
    }
}
