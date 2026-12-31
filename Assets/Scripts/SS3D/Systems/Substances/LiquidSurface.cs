using SS3D.Core.Behaviours;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The top of the liquid in an open container, where anyone can see it: a disc that rises as it fills and takes the colour
    /// of what's in it, again whenever that changes (a reaction keeps the volume and changes the colour). It stays level with the
    /// world as the container tips, and sloshes (RE-SS3D/SS3D#1337; owner, 2026-12-19: a wobble that shows there's liquid in
    /// there): a moving liquid's surface stands square to gravity less the container's acceleration, so it leans against a
    /// start, a stop or a swing and springs back, ringing for a moment. A vessel can instead give the liquid's own mesh (a water
    /// cooler's jug): that is drawn whole by the Liquid Fill shader and cut by the same level, leaning surface, so the liquid has
    /// the vessel's shape and the cut is its top. Presentation only, from what the container already sends and where each peer
    /// sees it.
    /// </summary>
    public sealed class LiquidSurface : MonoBehaviour
    {
        // Seconds it takes to rise from empty to full.
        private const float RiseSeconds = 0.5f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int FillId = Shader.PropertyToID("_Fill");
        private static readonly int FillRangeId = Shader.PropertyToID("_FillRange");
        private static readonly int FillNormalId = Shader.PropertyToID("_FillNormal");
        private static readonly int FillCentreId = Shader.PropertyToID("_FillCentre");
        private static readonly int FillExtentsId = Shader.PropertyToID("_FillExtents");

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

        [Tooltip("A disc one metre in radius, lying flat. Not needed with a liquid body.")]
        [SerializeField] private Renderer _surface;

        [Tooltip("Instead of the disc: the liquid's own mesh, in the vessel's space and drawn with the Liquid Fill shader, which "
                 + "cuts it at the surface.")]
        [SerializeField] private Renderer _body;

        [Tooltip("The body mesh's own lowest and highest points along y, metres.")]
        [SerializeField] private Vector2 _bodyRange = new(-0.35f, 0.35f);

        [Tooltip("How high the body's liquid stands (a fraction of its height from the foot) for each evenly spaced amount of it, "
                 + "empty to full, from LiquidProfile. Empty: straight up the mesh.")]
        [SerializeField] private float[] _levels;

        [Tooltip("Metres up the container the liquid stands with next to nothing in it (x) and full (y), and how far it reaches "
                 + "from the middle there.")]
        [SerializeField] private Vector2 _height = new(0f, 0.1f);
        [SerializeField] private Vector2 _radius = new(0.03f, 0.04f);

        [Tooltip("For a vessel that stands on its head in use (a water cooler's jug): while its top points down the liquid lies "
                 + "against the mouth and fills back towards the foot, as it does in a bottle held upside down.")]
        [SerializeField] private bool _fillsFromMouthWhenInverted;

        private MaterialPropertyBlock _block;
        private float _shown = -1f;
        private float _volume = -1f;
        private bool _changed = true;
        private bool _inverted;

        private bool _tracking;
        private Vector3 _lastPosition;
        private Quaternion _lastRotation;
        private Vector3 _velocity;
        private Vector2 _lean;
        private Vector2 _leanSpeed;

        // The surface's normal in the world, as the slosh has it.
        private Vector3 _planeNormal = Vector3.up;

        // What is seen of the liquid: its body, or the disc over it.
        private Renderer Shown => _body != null ? _body : _surface;

        // Hidden until it knows what it holds: an item's icon is a photo of a fresh copy, and shows it empty.
        private void Awake()
        {
            Shown.gameObject.SetActive(false);
            DedicatedServer.TurnOff(this);
        }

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
            Renderer shown = Shown;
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
                shown.SetPropertyBlock(_block);
                shown.gameObject.SetActive(!_container.IsEmpty);
            }

            if (shown.gameObject.activeSelf)
            {
                Slosh(Time.deltaTime);
            }
            else
            {
                _tracking = false;
            }

            bool inverted = IsInverted();
            if (full != _shown || inverted != _inverted)
            {
                // Where it was when this container came into being isn't news.
                _shown = _shown < 0f ? full : Mathf.MoveTowards(_shown, full, Time.deltaTime / RiseSeconds);
                _inverted = inverted;
                if (_body == null)
                {
                    float radius = Mathf.Lerp(_radius.x, _radius.y, _shown);
                    Transform surface = _surface.transform;
                    surface.localPosition = new Vector3(0f, inverted ? Mathf.Lerp(_height.y, _height.x, _shown) : Mathf.Lerp(_height.x, _height.y, _shown), 0f);
                    surface.localScale = new Vector3(radius, 1f, radius);
                }
            }

            if (_body != null && _body.gameObject.activeSelf)
            {
                ShowBody();
            }
        }

        // The surface is a plane through the body: how high it is in the middle of it, and the way it leans. The body's own origin
        // can be anywhere (the janitorial cart's bucket stands half a metre from the cart's). On its head the vessel's liquid lies
        // against the mouth, so what it holds is measured down from the top of the mesh.
        private void ShowBody()
        {
            _block.SetFloat(FillId, LiquidProfile.HeightAt(_levels, _inverted ? 1f - _shown : _shown));
            _block.SetVector(FillRangeId, new Vector4(_bodyRange.x, _bodyRange.y, 0f, 0f));
            _block.SetVector(FillNormalId, _planeNormal);
            Bounds body = _body.localBounds;
            _block.SetVector(FillCentreId, body.center);
            _block.SetVector(FillExtentsId, body.extents);
            _body.SetPropertyBlock(_block);
        }

        // Its top points down: a jug on a cooler.
        private bool IsInverted()
        {
            Transform vessel = Shown.transform.parent != null ? Shown.transform.parent : transform;
            return _fillsFromMouthWhenInverted && vessel.up.y < 0f;
        }

        private void Slosh(float deltaTime)
        {
            Transform vessel = Shown.transform.parent != null ? Shown.transform.parent : transform;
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
            if (_lean.magnitude >= MaxLean - 0.001f)
            {
                // Against its limit it stops there, or it would hang at full tilt while it lost the speed it kept gaining.
                Vector2 outward = _lean.normalized;
                _leanSpeed -= outward * Mathf.Max(0f, Vector2.Dot(_leanSpeed, outward));
            }

            Vector3 up = new Vector3(_lean.x, 1f, _lean.y).normalized;
            // Off the container's axis, the way the liquid sees it: an inverted jug's liquid lies on its mouth end.
            up = Vector3.RotateTowards(_inverted ? -vessel.up : vessel.up, up, MaxTilt * Mathf.Deg2Rad, 0f);
            _planeNormal = up;
            if (_body == null)
            {
                _surface.transform.rotation = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.FromToRotation(vessel.up, Vector3.up) * vessel.rotation;
            }
        }
    }
}
