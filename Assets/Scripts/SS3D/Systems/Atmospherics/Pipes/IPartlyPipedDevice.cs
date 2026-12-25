namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>A device between several networks, which works only once every port reaches one.</summary>
    public interface IPartlyPipedDevice
    {
        /// <summary>The network its gas leaves by, or else any port's that has one, so a half-piped device can still be read.</summary>
        GasPipeNetworkId AnyPortNetwork { get; }
    }
}
