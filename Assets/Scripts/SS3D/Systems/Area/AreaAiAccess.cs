namespace SS3D.Systems.Area
{
    /// <summary>What the station AI may do with a room, set per room in the map editor (ai-cyborgs.md §3). Saved with the map by number.</summary>
    public enum AreaAiAccess : byte
    {
        /// <summary>It knows the room and works its doors.</summary>
        Normal = 0,

        /// <summary>It knows the room, and can't work its doors: the armory, the Captain's office, its own room.</summary>
        OffLimits = 1,

        /// <summary>It is never told the room exists: an enemy's base.</summary>
        Hidden = 2,
    }
}
