namespace SS3D.Systems.Health
{
    /// <summary>
    /// What kind of brute a hit carries (combat.md §2 "brute or burn", refined). A tag on the hit: each zone keeps one
    /// Brute number. Slash bleeds most and is the only kind that severs; blunt bleeds least and breaks limbs sooner.
    /// Serialized on weapon prefabs: append, never reorder.
    /// </summary>
    public enum BruteType : byte
    {
        Blunt = 0,
        Slash = 1,
        Piercing = 2,
    }
}
