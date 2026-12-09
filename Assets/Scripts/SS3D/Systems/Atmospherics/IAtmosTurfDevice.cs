namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Server: a device that trades gas with the open tile it stands on and with no pipe, such as a gas canister.
    /// Ticked after turf diffusion and the pipe devices, every atmos tick.
    /// </summary>
    public interface IAtmosTurfDevice
    {
        void ServerTick(AtmosSimulation turfSimulation, float deltaTime);
    }
}
