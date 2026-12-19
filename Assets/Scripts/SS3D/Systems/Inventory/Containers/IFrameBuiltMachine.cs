using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Something on a machine that comes stocked when the map places it, such as an SMES's cells. A machine finished
    /// from a frame holds only what went into the frame (construction.md §9a), so the frame tells it, and it skips that
    /// stock. <c>SmesBattery</c> and <c>MachineCellStock</c> (the dispensers' cell) implement it; a machine that gains starting
    /// stock implements it too.
    /// </summary>
    public interface IFrameBuiltMachine
    {
        /// <summary>
        /// Server, right after a frame became this machine. Skip the starting stock, and store any parts the machine
        /// keeps (an SMES's megacells), removing each one it takes from <paramref name="frameParts"/>. The parts are
        /// loose at the frame's spot until then; the frame deletes whatever is left in the list.
        /// </summary>
        void ServerBuiltFromFrame(List<Item> frameParts);

        /// <summary>
        /// A part the machine keeps in a container of its own. Teardown drops what that container holds
        /// and spawns no new copy of the part.
        /// </summary>
        bool KeepsPart(string partAssetName);
    }
}
