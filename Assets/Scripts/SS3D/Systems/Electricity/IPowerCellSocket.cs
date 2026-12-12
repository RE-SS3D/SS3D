using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Electricity
{
    /// <summary>A place that holds one power cell: an APC behind its cover, a cell charger's slot.</summary>
    public interface IPowerCellSocket
    {
        /// <summary>The 1x1 container the cell sits in.</summary>
        AttachedContainer CellSlot { get; }

        /// <summary>The cell in the slot, or null.</summary>
        PowerCellItem Cell { get; }

        /// <summary>A power cell can be put in now: the slot is reachable, empty, and the machine can hold one.</summary>
        bool AcceptsCell { get; }

        /// <summary>Whether this slot takes a cell of that size at all.</summary>
        bool Fits(PowerCellItem cell);

        /// <summary>The cell in the slot can be taken out now.</summary>
        bool ReleasesCell { get; }

        /// <summary>Server: moves <paramref name="cell"/> from wherever it is into the slot.</summary>
        bool ServerInsertCell(Item cell);

        /// <summary>Server: moves the slot's cell into <paramref name="hand"/>.</summary>
        bool ServerTakeCellInto(Hand hand);
    }
}
