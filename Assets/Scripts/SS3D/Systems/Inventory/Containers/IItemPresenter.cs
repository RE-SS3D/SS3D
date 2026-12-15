using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// How a container shows what it holds: a hand's grip, the ID slot's point, an open locker's heap, a charger's slot. A
    /// new way of showing items is a new presenter on the container, registered with
    /// <see cref="AttachedContainer.SetPresenter"/>; a container without one hangs its items at its attachment offset.
    /// <para>
    /// Only <see cref="ItemPlacementApplier"/> calls a presenter, in the order the item's own holder changed, on every peer.
    /// The server runs the parenting (reach and hit zones see it); a presenter keeps its tweens to clients. A presenter that
    /// starts or stops showing an item calls <see cref="ItemPlacementApplier.Reapply"/>.
    /// </para>
    /// </summary>
    public interface IItemPresenter
    {
        /// <summary>The item came in from <paramref name="from"/> (null: from the world). The applier already froze it.</summary>
        void Present(Item item, AttachedContainer from);

        /// <summary>The item leaves for <paramref name="to"/> (null: the world, or gone). Take it off whatever holds it here.</summary>
        void Release(Item item, AttachedContainer to);

        /// <summary>The item is in plain view though the container hides what it holds (an open locker's heap).</summary>
        bool Shows(Item item);

        /// <summary>The item is still on its way to where this presenter shows it (a locker's heap settling).</summary>
        bool IsMoving(Item item) => false;
    }
}
