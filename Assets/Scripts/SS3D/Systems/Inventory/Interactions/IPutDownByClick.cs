namespace SS3D.Systems.Inventory.Interactions
{
    /// <summary>
    /// On an item that a plain click on the floor puts down, as one on a table does. Anything else is only put on the floor
    /// from the menu, with the drop key or by dragging it there (<see cref="DropInteraction.For"/>).
    /// </summary>
    public interface IPutDownByClick
    {
        bool PutDownByClick { get; }
    }
}
