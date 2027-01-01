using SS3D.Systems.Inventory.Items.Generic;

namespace SS3D.Systems.Economy
{
    /// <summary>Money as a thing (economy.md §7), paid into an account with the ID card for it, or with the device that card is in.</summary>
    public interface ICash
    {
        /// <summary>Server: pays it into the account behind <paramref name="card"/>. False, keeping it, when there is none.</summary>
        bool ServerDeposit(IDCard card);
    }
}
