namespace SS3D.Systems.Selection
{
    /// <summary>
    /// An object that can be carried anywhere: an item. Its selectables count as moving (<see cref="Selectable.CanMove"/>) even
    /// when it starts inside a tile object (an extinguisher in its wall cabinet, a cell in an APC), so it stays pickable once it
    /// is taken out.
    /// </summary>
    public interface IFreeObject
    {
    }
}
