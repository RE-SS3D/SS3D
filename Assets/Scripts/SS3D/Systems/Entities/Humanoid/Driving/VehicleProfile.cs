using SS3D.Data.AssetDatabases;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Driving
{
    /// <summary>One kind of vehicle: how it drives, the room it takes and the key it needs. Tuned here, while playing too.</summary>
    [CreateAssetMenu(menuName = "SS3D/Vehicles/Vehicle Profile", fileName = "VehicleProfile")]
    public sealed class VehicleProfile : ScriptableObject
    {
        [SerializeField]
        private DriveSpec _drive = new()
        {
            Speed = 3f,
            TurnRate = 180f,
            Acceleration = 6f,
            Coast = 8f,
            Brake = 15f,
            ReverseShare = 0.5f,
        };

        [SerializeField]
        [Tooltip("The circle round its centre that walls and furniture stop, metres. An open airlock leaves 0.4 m either side of its middle.")]
        private float _radius = 0.36f;

        [SerializeField]
        [Tooltip("How near its centre a standing person stops it, metres.")]
        private float _stopDistance = 0.75f;

        [SerializeField]
        [Tooltip("The front corners kept out of walls: half their distance apart, and how far ahead of the centre. Narrower than the circle, so a cart a little beside a doorway slides into it.")]
        private Vector2 _corners = new(0.24f, 0.37f);

        [SerializeField]
        [Tooltip("The room its rider needs where they stand, metres.")]
        private float _riderRadius = 0.25f;

        [SerializeField]
        [Tooltip("How far its steering turns at the full turn rate, degrees.")]
        private float _steerAngle = 35f;

        [SerializeField]
        [Tooltip("How far round from ahead its rider aims a gun, degrees.")]
        private AimArc _aimArc = new() { GunSide = 100f, Across = 70f, BothHands = 55f };

        [SerializeField]
        [Tooltip("The key it needs. None, and it drives without one.")]
        private ObjectAssetReference _key;

        public DriveSpec Drive => _drive;

        public float Radius => _radius;

        public float StopDistance => _stopDistance;

        public Vector2 Corners => _corners;

        public float RiderRadius => _riderRadius;

        public float SteerAngle => _steerAngle;

        public AimArc AimArc => _aimArc;

        public ObjectAssetReference Key => _key;
    }
}
