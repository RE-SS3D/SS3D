namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Sits beside an <see cref="AttachedContainer"/> whose items can lie in plain view, such as an open locker's. While
    /// <see cref="ItemsInReach"/>, a hand takes them like loose items (<see cref="OpenStorage"/>).
    /// </summary>
    public interface IOpenStorage
    {
        bool ItemsInReach { get; }
    }
}
