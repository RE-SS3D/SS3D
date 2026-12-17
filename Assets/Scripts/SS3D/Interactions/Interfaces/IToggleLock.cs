namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A component next to a <see cref="GenericToggleInteractionTarget"/> that can lock its switch both ways, e.g. an
    /// emitter's ID lock.
    /// </summary>
    public interface IToggleLock
    {
        bool ToggleLocked { get; }
    }
}
