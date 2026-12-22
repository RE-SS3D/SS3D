namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// A tool that only does its work while switched on, such as a welder's flame. Declared here, under everything that
    /// reads a held item, so a system can ask without importing the system the tool belongs to.
    /// </summary>
    public interface ISwitchedTool
    {
        bool IsSwitchedOn { get; }
    }
}
