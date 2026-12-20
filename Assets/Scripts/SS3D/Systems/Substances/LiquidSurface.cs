using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The top of the liquid in an open container, where anyone can see it: a disc that rises as it fills and takes the colour
    /// of what's in it, again whenever that changes (a reaction keeps the volume and changes the colour). It stays level with the
    /// world as the container tips, and sloshes (RE-SS3D/SS3D#1337; owner, 2026-12-19: a wobble that shows there's liquid in
    /// there): a moving liquid's surface stands square to gravity less the container's acceleration, so it leans against a
    /// start, a stop or a swing and springs back, ringing for a moment. Presentation only, from what the container already sends
    /// and where each peer sees it.
    /// </summary>
    public sealed class LiquidSurface : MonoBehaviour
    {
        // Seconds it takes to rise from empty to full.
        private const float RiseSeconds = 0.5f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        // The slosh: a spring that pulls the lean (the surface's slope, rise over run) towards the container's acceleration over
        // gravity, at about 1.5 Hz, dying away in a second or so. A swing of the container kicks it too.
        private const float Stiffness = 90f;
        private const float Damping = 4f;
        private const float SpinKick = 0.04f;
        private const float MaxLean = 0.45f;

        // Degrees the surface may stand off the container's own axis: past that it would cut through the walls of a cup
        // tipped on its side, and stays tipped with it.
        private const float MaxTilt = 35f;

        // Seconds the measured velocity is smoothed over, so a held item's frame-to-frame jitter doesn't shake it, and the
        // largest acceleration it heeds (m/s²), so a teleport or a spawn doesn't slam it.
        private const float VelocitySmoothing = 0.05f;
        private const float MaxAcceleration = 25f;
        [SerializeField] private SubstanceContainer _container;

        [Tooltip("A disc one metre in radius, lying flat.")]
        [SerializeField] private Renderer _surface;

        [Tooltip("Metres up the container the liquid stands with next to nothing in it (x) and full (y), and how far it reaches "
                 + "from the middle there.")]
        [SerializeField] private Vector2 _height = new(0f, 0.1f);
        [SerializeField] private Vector2 _radius = new(0.03f, 0.04f);

        private MaterialPropertyBlock _block;
        private float _shown = -1f;
        private float _volume = -1f;
        private bool _changed = true;

        private bool _tracking;
        private Vector3 _lastPosition;
        private Quaternion _lastRotation;
        private Vector3 _velocity;
        private Vector2 _lean;
        private Vector2 _leanSpeed;
        // Hidden until it knows what it holds: an item's icon is a photo of a fresh copy, and shows it empty.
        private void Awake() => _surface.gameObject.SetActive(false);

        private void OnEnable()
        {
            _changed = true;
            _tracking = false;
            if (_container != null)
            {
                _container.ContentsChanged += HandleContentsChanged;
            }
        }

        private void OnDisable()
        {
            if (_container != null)
            {
                _container.ContentsChanged -= HandleContentsChanged;
            }
        }

        private void HandleContentsChanged(SubstanceContainer container) => _changed = true;

        // After the hands have moved what they hold.
        private void LateUpdate()
        {
            float capacity = _container.CapacityMl;
            float volume = _container.CurrentVolumeMl;
            float full = capacity > 0f ? Mathf.Clamp01(volume / capacity) : 0f;
            if (volume != _volume || _changed)
            {
                _volume = volume;
                _changed = false;
                _block ??= new MaterialPropertyBlock();
                Color colour = _container.GetBlendColor();
                colour.a = 1f;
                _block.SetColor(ColorId, colour);
                _surface.SetPropertyBlock(_block);
                _surface.gameObject.SetActive(!_container.IsEmpty);
            }

            if (_surface.gameObject.activeSelf)
            {
                Slosh(Time.deltaTime);
            }
            else
            {
                _tracking = false;
            }

            if (full == _shown)
            {
                return;
            }

            // Where it was when this container came into being isn't news.
            _shown = _shown < 0f ? full : Mathf.MoveTowards(_shown, full, Time.deltaTime / RiseSeconds);
            float radius = Mathf.Lerp(_radius.x, _radius.y, _shown);
            Transform surface = _surface.transform;
            surface.localPosition = new Vector3(0f, Mathf.Lerp(_height.x, _height.y, _shown), 0f);
            surface.localScale = new Vector3(radius, 1f, radius);
        }

        private void Slosh(float deltaTime)
        {
            Transform vessel = _surface.transform.parent != null ? _surface.transform.parent : transform;
            if (deltaTime <= 0f)
            {
                return;
            }

            if (!_tracking)
            {
                _tracking = true;
                _lastPosition = vessel.position;
                _lastRotation = vessel.rotation;
                _velocity = Vector3.zero;
                _lean = Vector2.zero;
                _leanSpeed = Vector2.zero;
            }

            Vector3 velocity = Vector3.Lerp(_velocity, (vessel.position - _lastPosition) / deltaTime,
                1f - Mathf.Exp(-deltaTime / VelocitySmoothing));
            Vector3 acceleration = Vector3.ClampMagnitude((velocity - _velocity) / deltaTime, MaxAcceleration);
            _velocity = velocity;
            _lastPosition = vessel.position;

            (vessel.rotation * Quaternion.Inverse(_lastRotation)).ToAngleAxis(out float degrees, out Vector3 axis);
            _lastRotation = vessel.rotation;
            Vector3 spin = float.IsFinite(axis.x) ? axis * (Mathf.DeltaAngle(0f, degrees) * Mathf.Deg2Rad / deltaTime) : Vector3.zero;

            float gravity = Mathf.Max(1f, Physics.gravity.magnitude);
            Vector2 target = new Vector2(acceleration.x, acceleration.z) / gravity;
            Vector2 pull = (Stiffness * (target - _lean)) - (Damping * _leanSpeed);
            _leanSpeed += (pull * deltaTime) + (new Vector2(spin.z, -spin.x) * SpinKick);
            _lean = Vector2.ClampMagnitude(_lean + (_leanSpeed * deltaTime), MaxLean);

            Vector3 up = new Vector3(_lean.x, 1f, _lean.y).normalized;
            up = Vector3.RotateTowards(vessel.up, up, MaxTilt * Mathf.Deg2Rad, 0f);
            _surface.transform.rotation = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.FromToRotation(vessel.up, Vector3.up) * vessel.rotation;
        }
    }
}
