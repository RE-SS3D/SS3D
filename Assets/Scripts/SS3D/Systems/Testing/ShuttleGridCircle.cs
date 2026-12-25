using System.Collections.Generic;
using FishNet;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>Server, mppm:shuttle-grid: flies a grid round a circle, nose first, 10 m/s and 30°/s at full speed.</summary>
    public sealed class ShuttleGridCircle : MonoBehaviour
    {
        public const float FullSpeed = 10f;
        public const float TurnRate = 30f;
        public const float Radius = FullSpeed / (TurnRate * Mathf.Deg2Rad);

        /// <summary>m/s².</summary>
        private const float Acceleration = 5f;

        private ShuttleGrid _grid;
        private float _angle;
        private readonly Dictionary<uint, GridFrame> _flown = new();

        public Vector3 Centre { get; private set; }

        /// <summary>The speed it works up or down to, m/s.</summary>
        public float TargetSpeed { get; set; }

        public float Speed { get; private set; }

        public static Vector3 StartFor(Vector3 centre) => centre + (Vector3.right * Radius);

        /// <summary>Where the server had the grid at <paramref name="tick"/>, between two ticks too; false if it wasn't flying yet.</summary>
        public bool TryGetFlown(double tick, out GridFrame frame)
        {
            uint before = (uint)tick;
            frame = default;
            if (!_flown.TryGetValue(before, out GridFrame from) || !_flown.TryGetValue(before + 1, out GridFrame to))
            {
                return false;
            }

            frame = GridFrame.Between(from, to, (float)(tick - before), (float)InstanceFinder.TimeManager.TickDelta);
            return true;
        }

        public void Fly(ShuttleGrid grid, Vector3 centre)
        {
            (_grid, Centre) = (grid, centre);
            InstanceFinder.TimeManager.OnPreTick += Tick;
        }

        /// <summary>Where the grid will be in <paramref name="seconds"/> at the speed it has.</summary>
        public Vector3 Ahead(float seconds) => At(_angle + (Speed * seconds / Radius));

        private Vector3 At(float angle) => Centre + (new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Radius);

        private void Tick()
        {
            float seconds = (float)InstanceFinder.TimeManager.TickDelta;
            Speed = Mathf.MoveTowards(Speed, TargetSpeed, Acceleration * seconds);
            _angle += Speed * seconds / Radius;
            GridFrame frame = new(At(_angle), -_angle * Mathf.Rad2Deg);
            _flown[InstanceFinder.TimeManager.Tick] = frame;
            _grid.ServerSetFrame(frame.Position, frame.Yaw);
        }

        private void OnDestroy()
        {
            if (InstanceFinder.TimeManager != null)
            {
                InstanceFinder.TimeManager.OnPreTick -= Tick;
            }
        }
    }
}
