using System;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// What holds a loose item still in the world (contributor-scale debt D-20). Each hold is a named flag with one owner,
    /// not a count: setting it twice holds once, and only the owner lets go. A stored item or one in a pipe is held by its
    /// holder instead (<see cref="Item.Holder"/>), and storing an item lets go of every hold.
    /// </summary>
    [Flags]
    public enum ItemHolds : byte
    {
        None = 0,

        /// <summary>A charge stuck to a wall or door; <c>TimedCharge</c> owns it.</summary>
        WallMount = 1 << 0,

        /// <summary>A bomb bolted to the floor; <c>SyndicateBomb</c> owns it.</summary>
        Bolted = 1 << 1,

        /// <summary>
        /// The disk seated in the nuclear device. The one hold whose owner isn't on the item: the <c>Nuke</c> lets go when
        /// the disk leaves the slot or the device goes, and any release to the world lets go too.
        /// </summary>
        NukeSlot = 1 << 2,
    }
}
