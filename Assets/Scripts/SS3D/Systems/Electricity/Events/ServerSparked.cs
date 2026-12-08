using Coimbra.Services.Events;
using UnityEngine;

namespace SS3D.Systems.Electricity.Events
{
    /// <summary>Server: something sparked at <see cref="Position"/>. Atmospherics ignites plasma there.</summary>
    public partial struct ServerSparked : IEvent
    {
        public Vector3 Position;

        public float Temperature;

        public ServerSparked(Vector3 position, float temperature)
        {
            Position = position;
            Temperature = temperature;
        }
    }
}
