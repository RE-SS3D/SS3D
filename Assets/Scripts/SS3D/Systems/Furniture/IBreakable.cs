namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Something on the station that can be broken and stop working (<c>BreakableDevice</c>). Furniture reads it here, so it
    /// doesn't depend on the structural damage code, which depends on furniture.
    /// </summary>
    public interface IBreakable
    {
        bool IsBroken { get; }
    }
}
