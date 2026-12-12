namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Interface for devices that store electrical energy and feed it back into the grid.
    /// Stored values are kWh; charge and discharge rates are kW per tick (<see cref="IChargeStore"/>).
    /// </summary>
    public interface IPowerStorage : IElectricDevice, IChargeStore
    {
        /// <summary>
        /// Whether the storage can send or receive power.
        /// </summary>
        bool IsOn { get; }
    }
}
