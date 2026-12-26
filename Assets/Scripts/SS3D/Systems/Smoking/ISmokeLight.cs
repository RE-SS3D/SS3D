namespace SS3D.Systems.Smoking
{
    /// <summary>Something whose flame or ember lights a smoke: a lit Zippo, a lit welder, the end of another lit smoke.</summary>
    public interface ISmokeLight
    {
        bool IsBurning { get; }
    }
}
