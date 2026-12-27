namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// Something whose flame or ember lights a smoke: a lit Zippo, a lit welder, the end of another lit smoke. It offers
    /// <see cref="LightSmokeInteraction.WithClicked"/> among its own interactions, and <see cref="LightSmokeInteraction.AddFor"/> to a clicked body.
    /// </summary>
    public interface ISmokeLight
    {
        bool IsBurning { get; }
    }
}
