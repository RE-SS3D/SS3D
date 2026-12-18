namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>Numbers of the pipe network.</summary>
    public static class DisposalConstants
    {
        /// <summary>
        /// World units per second a capsule travels along the pipe network: /tg/'s, a tile every tick of its 20 a second
        /// (<c>disposalholder/start_moving</c>).
        /// </summary>
        public const float TransitSpeed = 20f;
    }
}
