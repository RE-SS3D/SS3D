namespace SS3D.Systems.Inventory.Interactions
{
    /// <summary>
    /// A held item that does its own job where a plain click lands (a mop mops there, a trash bag gathers), so a click that
    /// catches a backpack or a locker instead must not put it away (owner, 2026-12-23). Storing it is in the right-click menu
    /// only (<see cref="MenuOnlyStoreInteraction"/>), and a click on a worn bag doesn't store it either
    /// (<see cref="Containers.ItemStorage.TryFindStoreTarget"/>); dragging it and a click on an empty slot still do.
    /// </summary>
    public interface INotStoredByClick
    {
    }
}
