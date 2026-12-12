namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Anything that holds energy in kWh and gives or takes kW per tick: a power cell, an SMES, an APC's cell.
    /// It needs no tile object, so a cell lying on the floor or in a hand is one too; <see cref="IPowerStorage"/> adds
    /// the grid side (a placed device on a circuit).
    /// </summary>
    public interface IChargeStore
    {
        /// <summary>Energy currently stored in kWh.</summary>
        float StoredEnergyKwh { get; }

        /// <summary>Maximum storable energy in kWh.</summary>
        float MaxCapacityKwh { get; }

        /// <summary>Remaining storage headroom in kWh.</summary>
        float RemainingCapacityKwh { get; }

        /// <summary>Maximum discharge rate in kW per tick.</summary>
        float MaxDischargeRateKw { get; }

        /// <summary>Maximum charge rate in kW per tick.</summary>
        float MaxChargeRateKw { get; }

        /// <summary>Maximum deliverable power this tick in kW.</summary>
        float MaxDeliverableKw(float tickSeconds);

        /// <summary>Discharge up to the requested kW this tick, respecting rate and stored energy.</summary>
        /// <returns>kW actually delivered this tick.</returns>
        float RemovePowerKw(float requestedKw, float tickSeconds);

        /// <summary>Charge up to the requested kW this tick, respecting rate and remaining capacity.</summary>
        /// <returns>kW actually absorbed this tick.</returns>
        float AddPowerKw(float requestedKw, float tickSeconds);
    }
}
