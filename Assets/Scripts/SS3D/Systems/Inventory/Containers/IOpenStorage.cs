using SS3D.Interactions.Interfaces;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Sits beside an <see cref="AttachedContainer"/> whose items can lie in plain view, such as an open locker's. While
    /// <see cref="ItemsInReach"/>, a hand takes them like loose items (<see cref="OpenStorage"/>).
    /// </summary>
    public interface IOpenStorage
    {
        bool ItemsInReach { get; }

        /// <summary>What a click with an item that doesn't fit does, on the container and on what lies in it. Null: nothing of its own.</summary>
        IInteraction WhenFull => null;
    }
}
