using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>Something that reads radiation pulses that reach it, such as a geiger counter (/tg/ <c>COMSIG_IN_RANGE_OF_IRRADIATION</c>).</summary>
    public interface IRadiationSensor
    {
        Vector3 SensorPosition { get; }

        /// <summary>Server: a pulse reached the sensor's tile, reading <paramref name="danger"/>.</summary>
        void ServerSense(RadiationDanger danger);
    }
}
