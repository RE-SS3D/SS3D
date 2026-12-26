using UnityEngine;

namespace SS3D.Systems.Vehicles
{
    /// <summary>
    /// A vehicle whose key is in shakes as its engine idles, as the engineering borg does. Each peer sees to its own from the
    /// key it sees: nothing is sent. What stands on the floor (its wheels) is left out of <see cref="_body"/>.
    /// </summary>
    /// <remarks>Before <see cref="VehicleSteering"/>, so the rider's hands go with the bars.</remarks>
    [DefaultExecutionOrder(2)]
    public sealed class VehicleEngineShake : MonoBehaviour
    {
        /// <summary>The most it leans, degrees each way, and hops, metres.</summary>
        public const float Lean = 0.7f;
        public const float Hop = 0.004f;

        /// <summary>It comes back to where it was after this long (s): the borg's idle.</summary>
        public const float Period = 0.6f;

        /// <summary>From still to shaking, and back (s).</summary>
        private const float StartSeconds = 0.5f;

        [SerializeField]
        private VehicleIgnition _ignition;

        [SerializeField]
        [Tooltip("Shakes, with all that hangs on it. At rest it lies on the vehicle, not turned.")]
        private Transform _body;

        private float _running;
        private float _time;

        /// <summary>
        /// How it leans and hops <paramref name="time"/> seconds in, <paramref name="running"/> (0 to 1) of the way to its full
        /// shake: uneven jolts, not a swing.
        /// </summary>
        public static (Vector3 Hop, Vector3 Lean) At(float time, float running)
        {
            float turn = time / Period * Mathf.PI * 2f;
            float pitch = (0.6f * Mathf.Sin(turn * 2f)) + (0.4f * Mathf.Sin((turn * 5f) + 1f));
            float roll = (0.6f * Mathf.Sin((turn * 3f) + 2f)) + (0.4f * Mathf.Sin(turn * 7f));
            float hop = Mathf.Abs(Mathf.Sin(turn * 4f));
            return (new Vector3(0f, hop * Hop * running, 0f), new Vector3(pitch, 0f, roll) * (Lean * running));
        }

        // Two carts side by side don't shake as one.
        private void OnEnable() => _time = Random.value * Period;

        private void LateUpdate()
        {
            bool isOn = _ignition != null && _ignition.HasKey;
            if (_body == null || (!isOn && _running <= 0f))
            {
                return;
            }

            _running = Mathf.MoveTowards(_running, isOn ? 1f : 0f, Time.deltaTime / StartSeconds);
            _time = Mathf.Repeat(_time + Time.deltaTime, Period);
            (Vector3 hop, Vector3 lean) = At(_time, _running);
            _body.SetLocalPositionAndRotation(hop, Quaternion.Euler(lean));
        }
    }
}
