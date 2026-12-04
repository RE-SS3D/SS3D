namespace SS3D.Systems.Health
{
    /// <summary>
    /// Which side of the body's midline a hit landed on, from the victim's point of view. Chest and groin hits
    /// damage the lung on their side more (health.md §3). Sources with no point of impact send <see cref="Center"/>.
    /// </summary>
    public enum HitSide
    {
        Center = 0,
        Left = 1,
        Right = 2,
    }
}
