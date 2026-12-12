namespace SS3D.Systems.Tile
{
    /// <summary>A door something else can shut in, such as an airlock inside a shut firelock. The tile code reads it here, so it doesn't depend on furniture.</summary>
    public interface ISealableDoor
    {
        bool IsSealed { get; }
    }
}
