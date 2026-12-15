namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Tools recognized by assembly steps, resolved by generated item asset id (decision 21).
    /// </summary>
    public enum AssemblyToolKind : byte
    {
        None = 0,
        Welder = 1,
        Crowbar = 2,
        Screwdriver = 3,
        Wirecutters = 4,
        Wrench = 5,
        Hatchet = 6,
    }
}
