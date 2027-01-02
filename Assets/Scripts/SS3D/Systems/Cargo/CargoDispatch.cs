using System.Collections.Generic;

namespace SS3D.Systems.Cargo
{
    /// <summary>What CentCom shipped as the shuttle left, and what stayed in the cart for want of money.</summary>
    public sealed class CargoDispatch
    {
        public List<CargoOrder> Shipped { get; } = new();

        /// <summary>Each with what its payer needed to have.</summary>
        public List<(CargoOrder Order, int Needed)> Unpaid { get; } = new();

        /// <summary>The goodies whose buyers had to pay for a crate (<see cref="CargoLedger.GoodyCrateFee"/>).</summary>
        public List<CargoOrder> Feed { get; } = new();

        /// <summary>Orders the materials market could not fill, and what of them doesn't come.</summary>
        public List<(CargoOrder Order, string What)> Adjusted { get; } = new();
    }
}
