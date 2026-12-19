using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Something on a machine that comes stocked when the map places it: starting items, its basic parts.
    /// A machine finished from a frame holds only what went into the frame (construction.md §9a), so the
    /// frame tells it, and it skips that stock.
    /// </summary>
    public interface IFrameBuiltMachine
    {
        /// <summary>
        /// Server, right after a frame became this machine. Skip the starting stock, and store any parts the machine
        /// keeps (its board and stock parts), removing each one it takes from <paramref name="frameParts"/>. The parts are
        /// loose at the frame's spot until then; the frame deletes whatever is left in the list.
        /// </summary>
        void ServerBuiltFromFrame(List<Item> frameParts);
    }
}
