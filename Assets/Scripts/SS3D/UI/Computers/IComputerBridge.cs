namespace SS3D.UI.Computers
{
    /// <summary>What a screen asks of the device behind it. The server checks every one of these again.</summary>
    public interface IComputerBridge
    {
        /// <summary>Opens an installed app; an empty id is the home page.</summary>
        void OpenApp(string id);

        /// <summary>Something done in the open app (<see cref="SS3D.Systems.Computers.ComputerInput"/>).</summary>
        void Input(string app, byte action, int value, string text);
    }
}
