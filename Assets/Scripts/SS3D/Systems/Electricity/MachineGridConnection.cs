namespace SS3D.Systems.Electricity
{
    /// <summary>Takes a machine on and off the power grid while it lives, as its floor bolts come undone or hold it again.</summary>
    public static class MachineGridConnection
    {
        /// <summary>Server: puts <paramref name="device"/> on the grid.</summary>
        public static void Connect(ElectricitySubSystem electricity, IElectricDevice device) =>
            electricity.AddElectricalElement(device);

        /// <summary>
        /// Server: takes <paramref name="device"/> off the grid and switches it off: no tick reaches it any more to do that.
        /// A despawning one needs only <see cref="ElectricitySubSystem.RemoveElectricalElement"/>; its power handlers must not run.
        /// </summary>
        public static void Disconnect(ElectricitySubSystem electricity, IElectricDevice device)
        {
            electricity.RemoveElectricalElement(device);
            if (device is IPowerConsumer consumer)
            {
                consumer.PowerStatus = PowerStatus.Inactive;
            }
        }
    }
}
