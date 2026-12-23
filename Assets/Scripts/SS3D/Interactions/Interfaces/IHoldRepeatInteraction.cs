namespace SS3D.Interactions.Interfaces
{
    /// <summary>A held item's verb that goes on for as long as the use key is held (drinking): gulp after gulp.</summary>
    public interface IHoldRepeatInteraction
    {
        /// <summary>Seconds from one run to the next.</summary>
        float RepeatSeconds { get; }
    }
}
