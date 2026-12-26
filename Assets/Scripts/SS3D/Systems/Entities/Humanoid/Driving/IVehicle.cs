using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Driving
{
    /// <summary>A seat its sitter drives, as the body sees it: found with <see cref="SeatRegistry.TryGetVehicle"/>.</summary>
    public interface IVehicle : ISeat
    {
        VehicleProfile Profile { get; }

        /// <summary>The fixed things round it, for a pose it would take.</summary>
        IVehicleRoom Room { get; }

        /// <summary>Where the rider stands, from its centre in its own space, on the floor.</summary>
        Vector3 RiderOffset { get; }

        /// <summary>It has the key it needs.</summary>
        bool MayDrive { get; }

        /// <summary>Server: its rider steers a vehicle that has no key in it; it says so now and then.</summary>
        void ServerWarnNoKey();
    }
}
