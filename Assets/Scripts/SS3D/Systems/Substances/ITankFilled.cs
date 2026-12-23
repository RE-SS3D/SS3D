namespace SS3D.Systems.Substances
{
    /// <summary>
    /// A vessel that takes its own amount from a water or fuel tank a click, not the one it pours at: a spray bottle, whose
    /// squirt would take fifty clicks to fill it (<see cref="FillAtTankInteraction"/>).
    /// </summary>
    public interface ITankFilled
    {
        float TankFillMl { get; }
    }
}
