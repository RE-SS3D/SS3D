namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A target that can be shut where no hand gets to it, such as a body under a stasis bed's cover.
    /// <see cref="Extensions.InteractionExtensions.RangeCheck"/> fails on it from any side while it says so.
    /// </summary>
    public interface IOutOfReach
    {
        bool OutOfReach { get; }
    }
}
