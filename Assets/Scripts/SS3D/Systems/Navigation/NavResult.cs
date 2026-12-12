namespace SS3D.Systems.Navigation
{
    public enum NavResult
    {
        Found = 0,

        /// <summary>The goal can't be reached, or is not a passable tile.</summary>
        NoPath = 1,

        /// <summary>The search gave up after <see cref="GridPathfinder.MaxNodes"/> tiles, or the path is longer than allowed.</summary>
        TooFar = 2,
    }
}
