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

        public Vector3 Centre { get; private set; }

        /// <summary>The speed it works up or down to, m/s.</summary>
        public float TargetSpeed { get; set; }

        public float Speed { get; private set; }

        public static Vector3 StartFor(Vector3 centre) => centre + (Vector3.right * Radius);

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
            _grid.ServerSetFrame(At(_angle), -_angle * Mathf.Rad2Deg);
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
