namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Interface to use for anything that need power to function, such as lamps, or electric devices.
    /// </summary>
    public interface IPowerConsumer : IElectricDevice
    {
        /// <summary>
        /// kW it draws while powered. An implementation tells the tick when this changes
        /// (<see cref="ElectricitySubSystem.NotifyDrawChanged"/>), or the change is never seen.
        /// </summary>
        float PowerNeeded { get; }

        PowerStatus PowerStatus { get; set; }

        PowerChannel Channel { get; }
    }
}
