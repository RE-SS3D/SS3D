namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A component next to <see cref="FloorBolts"/> that keeps them done up, such as a machine frame holding a board that
    /// needs it bolted (/tg/'s <c>needs_anchored</c>).
    /// </summary>
    public interface IBoltLock
    {
        bool BoltLocked { get; }
    }
}
