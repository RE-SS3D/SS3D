using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Driving
{
    /// <summary>The room round a vehicle aboard a shuttle, asked in the shuttle's terms.</summary>
    internal sealed class GridRoom : IVehicleRoom
    {
        private readonly IVehicleRoom _world;
        private readonly GridFrame _frame;

        private GridRoom(IVehicleRoom world, in GridFrame frame)
        {
            _world = world;
            _frame = frame;
        }

        /// <summary><paramref name="world"/> itself where the frame is the world's.</summary>
        public static IVehicleRoom On(IVehicleRoom world, in GridFrame frame) =>
            world == null || (frame.Yaw == 0f && frame.Position == Vector3.zero) ? world : new GridRoom(world, frame);

        public int Blocked(Vector3 position, float yaw) => _world.Blocked(_frame.PointToWorld(position), yaw + _frame.Yaw);

        public bool Clear(Vector3 position, float yaw) => _world.Clear(_frame.PointToWorld(position), yaw + _frame.Yaw);
    }
}
