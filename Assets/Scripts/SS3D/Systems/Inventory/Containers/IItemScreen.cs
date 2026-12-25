namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// An item with a screen of its own (a PDA). Its slot in the inventory shows the open button that storage has, which opens
    /// and closes the screen.
    /// </summary>
    public interface IItemScreen
    {
        /// <summary>Client: its screen is open here.</summary>
        bool IsScreenOpen { get; }

        /// <summary>Client: asks the server to open the screen, or closes it. The server decides who may.</summary>
        void ClientToggleScreen();
    }
}
