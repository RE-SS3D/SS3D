namespace SS3D.Systems.Substances
{
    /// <summary>What a pill's verbs say. Keys in the Examine table's <c>action.</c> range, as <see cref="PourLines"/>'s.</summary>
    public static class PillLines
    {
        public const string Trying = "action.pill_trying";
        public const string Swallowed = "action.pill_swallowed";
        public const string Given = "action.pill_given";
        public const string StomachFull = "action.pill_stomach_full";
        public const string Dissolved = "action.pill_dissolved";
        public const string NoRoom = "action.pill_no_room";
    }
}
