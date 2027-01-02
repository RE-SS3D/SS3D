using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Something on a machine that counts what it holds instead of keeping the items (a photocopier's paper). Taking the
    /// machine apart gives it back.
    /// </summary>
    public interface IMachineStock
    {
        /// <summary>Server, as the machine is taken apart: spawns what it counts at its own place and adds it to <paramref name="released"/>.</summary>
        void ServerReleaseStock(List<Item> released);
    }
}
