namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Tools recognized by assembly steps. Welder and crowbar resolve through <c>ConstructionTool.Is</c>;
    /// screwdriver and wirecutters resolve by generated item asset id (decision 21).
    /// </summary>
    public enum AssemblyToolKind : byte
    {
        None = 0,
        Welder = 1,
        Crowbar = 2,
        Screwdriver = 3,
        Wirecutters = 4,
    }
}
