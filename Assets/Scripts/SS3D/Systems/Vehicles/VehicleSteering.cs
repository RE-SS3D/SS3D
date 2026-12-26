using SS3D.Systems.Entities.Humanoid.Driving;
using UnityEngine;

namespace SS3D.Systems.Vehicles
{
    /// <summary>
    /// Turns a vehicle's bars and its steered wheel as it turns, on each peer from the turn it sees: nothing is sent. A steered
    /// wheel at the back swings the other way from the bars.
    /// </summary>
    /// <remarks>After the vehicle has followed its rider, before the rider's body poses with its hands on the bars (<c>ProceduralGameBody</c>, order 5).</remarks>
    [DefaultExecutionOrder(3)]
    public sealed class VehicleSteering : MonoBehaviour
    {
        /// <summary>How quickly the steering follows, per second.</summary>
        private const float Ease = 10f;

        [SerializeField]
        private RiddenVehicle _vehicle;

        [SerializeField]
        [Tooltip("Turns with the vehicle.")]
        private Transform _bars;

        [SerializeField]
        [Tooltip("Swings against the turn: the steered wheel is at the back.")]
        private Transform _rearWheel;

        private Quaternion _barsRest;
        private Quaternion _wheelRest;
        private float _lastYaw;
        private float _angle;

        /// <summary>What the rider's hands hold: the bars' pivot and how far they have turned from rest, world.</summary>
        public bool TryGetBars(out Vector3 pivot, out Quaternion turned)
        {
            pivot = _bars != null ? _bars.position : default;
            turned = Quaternion.AngleAxis(_angle, transform.up);
            return _bars != null;
        }

        private void Awake()
        {
            _barsRest = _bars != null ? _bars.localRotation : Quaternion.identity;
            _wheelRest = _rearWheel != null ? _rearWheel.localRotation : Quaternion.identity;
        }

        private void OnEnable() => _lastYaw = transform.localEulerAngles.y;

        private void LateUpdate()
        {
            // Against what it hangs under: a shuttle that turns doesn't turn the wheel.
            float yaw = transform.localEulerAngles.y;
            float turn = Mathf.DeltaAngle(_lastYaw, yaw);
            _lastYaw = yaw;
            if (Time.deltaTime <= 0f || _vehicle == null || _vehicle.Profile == null)
            {
                return;
            }

            VehicleProfile profile = _vehicle.Profile;
            bool driven = _vehicle.Sitter != null;
            float wanted = driven ? DriveRules.SteerAngle(turn / Time.deltaTime, profile.Drive.TurnRate, profile.SteerAngle) : 0f;
            _angle = Mathf.Lerp(_angle, wanted, 1f - Mathf.Exp(-Ease * Time.deltaTime));
            Turn(_bars, _barsRest, _angle);
            Turn(_rearWheel, _wheelRest, -_angle);
        }

        /// <summary>About the vehicle's up, whatever way the part's own axes came out of the model.</summary>
        private void Turn(Transform part, Quaternion rest, float angle)
        {
            if (part == null)
            {
                return;
            }

            part.localRotation = rest;
            part.Rotate(transform.up, angle, Space.World);
        }
    }
}
