namespace SS3D.Data.Persistence
{
    /// <summary>
    /// An object saved as a record of its own: an item, or a placed tile object. Stored in a container an item is parented
    /// under its holder, and a tile prefab can nest other tile objects (a door with its walls), so <see cref="ObjectSetup"/>
    /// stops at it: its setup travels in its own record, not as the holder's.
    /// </summary>
    public interface ISetupRecordRoot
    {
    }
}
