namespace SS3D.Systems.Tile
{
    /// <summary>A placed object that leaves something of its own behind when damage destroys it, unless a blast leaves nothing of it.</summary>
    public interface IStructuralBreak
    {
        /// <summary>Server: damage destroyed it; it is about to come off the map.</summary>
        void ServerBrokenByDamage();
    }
}
