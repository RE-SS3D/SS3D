using SS3D.Systems.Liquids;

namespace SS3D.Systems.Cleaning
{
    /// <summary>The two soles of one pair of shoes, or of one body's bare feet.</summary>
    public sealed class SolePair
    {
        private Sole _left;
        private Sole _right;

        public ref Sole this[bool isLeft]
        {
            get
            {
                if (isLeft)
                {
                    return ref _left;
                }

                return ref _right;
            }
        }

        /// <summary>The dirt of both (<see cref="Sole.PackDirt"/>), the left in the low half.</summary>
        internal ulong PackDirt(FloorLiquidKinds kinds) => _left.PackDirt(kinds) | ((ulong)_right.PackDirt(kinds) << 32);
    }
}
