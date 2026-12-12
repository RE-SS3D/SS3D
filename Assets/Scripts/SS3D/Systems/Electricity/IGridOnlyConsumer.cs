namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// A consumer that runs on grid power alone (a cell charger, /tg/ <c>charge_cell(..., grid_only = TRUE)</c>): the room's
    /// APC cell never covers it, so it can never drain the cell it sits beside. Regular consumers are funded first, and
    /// this one gets what grid power is left.
    /// </summary>
    public interface IGridOnlyConsumer : IPowerConsumer
    {
        /// <summary>
        /// Server, once per tick it was funded: the machine received <paramref name="kw"/> of grid power for
        /// <paramref name="tickSeconds"/>, so it books the work that power pays for (charging a cell).
        /// </summary>
        void ServerOnFunded(float kw, float tickSeconds);
    }
}
