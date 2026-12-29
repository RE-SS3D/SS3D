using System;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Vending
{
    /// <summary>
    /// A vending machine's stock, for what shows it (<see cref="VendorShelves"/>). Here rather than in the machine's screen, so the
    /// shelves needn't depend on the UI.
    /// </summary>
    public interface IVendorStock
    {
        /// <summary>Server: one product's stock went down (its number).</summary>
        event Action<int> ServerStockChanged;

        int ProductCount { get; }

        /// <summary>What it sells, on every peer; null for a product that has none set.</summary>
        ItemObjectSo ProductAt(int productIndex);

        /// <summary>Server: units of one product still in the machine (not counting the tray).</summary>
        int StockOf(int productIndex);

        /// <summary>
        /// Server: one unit of a product tumbles out of the machine's front from <paramref name="from"/>, where it stood.
        /// False when none is left but the one somebody has just paid for.
        /// </summary>
        bool ServerSpill(int productIndex, Vector3 from);
    }
}
