namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A component that can cover its whole object, as wrapping paper does a locker: while it does, the object offers only
    /// what the cover keeps, and is examined as the cover.
    /// </summary>
    public interface IObjectCover
    {
        bool Covering { get; }

        /// <summary>Whether <paramref name="target"/> can still be reached while covering.</summary>
        bool Keeps(IInteractionTarget target);

        string CoverName { get; }

        string CoverDescription { get; }
    }
}
