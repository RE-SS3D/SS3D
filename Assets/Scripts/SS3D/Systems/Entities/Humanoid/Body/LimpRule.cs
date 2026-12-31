namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>Which leg a body limps on, from how hurt each one is (a share of the disabled line, 0 to 1).</summary>
    public static class LimpRule
    {
        /// <summary>A leg hurt no more than this carries the body as before.</summary>
        public const float Threshold = 0.3f;

        /// <summary>The worse leg past the threshold; the right one when both are as bad.</summary>
        public static LimpSide SideOf(float left, float right)
        {
            if (left > Threshold && left > right)
            {
                return LimpSide.Left;
            }

            return right > Threshold ? LimpSide.Right : LimpSide.None;
        }
    }
}
