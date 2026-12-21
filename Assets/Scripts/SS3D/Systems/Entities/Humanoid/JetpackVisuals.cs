using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// What a jetpack in use looks like, on every client (armor.md §3). While the worn jetpack is on, a small pilot flame shows
    /// at each thruster on the shoulder blades, even on a deck, so the wearer can see it is on (as /tg/'s jetpack shows its
    /// "-on" sprite). While the body floats on it, the flames grow blue-white with the push and glow on the body below. It is
    /// silent, as /tg/'s jetpacks are, and makes no smoke, since there is no air for it (owner, 2026-12-20). It follows the
    /// body's own motion as this client sees it (its acceleration), so it needs nothing synced beyond the switch and the float,
    /// and a remote body looks the same as your own.
    /// </summary>
    /// <remarks>
    /// Lives on the Human root without a RequireComponent: the lobby's preview body strips every NetworkBehaviour.
    /// </remarks>
    [DefaultExecutionOrder(-50)]
    public sealed class JetpackVisuals : MonoBehaviour
    {
        /// <summary>Faster than this between two frames is a teleport, not flight, m/s.</summary>
        private const float MaxTrackedSpeed = 20f;

        /// <summary>No push read off the body's motion counts for more than this, m/s² (a shove, a snap correction).</summary>
        private const float MaxTrackedAcceleration = 10f;

        /// <summary>Points around the flame cone, and rings along it.</summary>
        private const int FlameSides = 14;
        private const int FlameRings = 10;

        /// <summary>One flame mesh and material for every jetpack, made on first use (an asset cache, not session state).</summary>
        private static readonly FlameAssets Flame = new();
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int CoreId = Shader.PropertyToID("_Core");

        /// <summary>
        /// The right thruster's mouth in the rig's chest bone space (the left one mirrors it), measured off the hardsuit mesh:
        /// the lower end of its cylinder. Not a serialized field: it is a fact of the mesh, and a field's default never reaches
        /// a prefab that does not store it.
        /// </summary>
        private static readonly Vector3 NozzleMouth = new(0.17f, 0.117f, -0.158f);

        /// <summary>Which way the right thruster's mouth points in that space: along its cylinder, down and well back.</summary>
        private static readonly Vector3 NozzleAxis = new Vector3(0.06f, -0.804f, -0.592f).normalized;

        /// <summary>The soft blue haze round each flame, against the flame itself: wider, a touch longer, dimmer, no white core.</summary>
        private const float HaloWidth = 2.6f;
        private const float HaloLength = 1.15f;
        private const float HaloIntensity = 0.3f;

        [Header("Burn")]
        [Tooltip("Thrust, m/s², that counts as a full burn.")]
        [SerializeField] private float _fullThrust = 3f;

        [Header("Flame")]
        [Tooltip("Flame length, metres, while the jetpack only holds the body still, and at a full burn.")]
        [SerializeField] private float _pilotLength = 0.1f;
        [SerializeField] private float _fullLength = 0.5f;
        [Tooltip("Flame radius at the thruster's mouth, metres.")]
        [SerializeField] private float _flameRadius = 0.032f;
        [SerializeField] private float _pilotIntensity = 0.7f;
        [SerializeField] private float _fullIntensity = 1.6f;
        [Tooltip("The glow the flames cast on the body and what is near, at a full burn (URP point light intensity).")]
        [SerializeField] private float _glowIntensity = 1.5f;
        [SerializeField] private Color _glowColor = new(0.55f, 0.8f, 1f);

        /// <summary>
        /// How fast the Animator's floating clip plays for a body hovering on the jetpack, against a tumbling body's 1: its legs,
        /// which take that clip, only steady themselves (owner, 2026-12-20).
        /// </summary>
        private const float HoverFloatRate = 0.25f;

        private EvaGearController _gear;
        private HumanoidBodyStateMachine _body;
        private Animator _animator;
        private bool _hasFloatRate;
        private Transform _chest;
        /// <summary>Left flame, right flame, left halo, right halo; made on first use.</summary>
        private readonly MeshRenderer[] _flames = new MeshRenderer[4];
        private Light _glow;
        private MaterialPropertyBlock _flameBlock;
        private float _flameLength;
        private bool _headless;
        private bool _wasOn;
        private Vector3 _lastPosition;
        private Vector3 _velocity;
        private Vector3 _acceleration;
        private float _burn;
        private bool _tracking;

        /// <summary>How hard the jetpack is burning now, 0–1, as this client sees it.</summary>
        public float Burn => _burn;

        /// <summary>How long the thrusters' flames are now, metres; 0 while they are out (or on a headless server).</summary>
        public float FlameLength => _flames[0] != null && _flames[0].gameObject.activeSelf ? _flameLength : 0f;

        private void Awake()
        {
            _gear = GetComponent<EvaGearController>();
            _body = GetComponent<HumanoidBodyStateMachine>();
            _headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        }

        private void Start()
        {
            _lastPosition = transform.position;
            FindChest();
        }

        /// <summary>The chest bone the thrusters ride on, once the rig has it (a body's rig can come after its Start).</summary>
        private void FindChest()
        {
            if (_chest != null)
            {
                return;
            }

            Animator animator = FindAnimator();
            if (animator == null || !animator.isHuman)
            {
                return;
            }

            // The hardsuit's thrusters are skinned to the rig's chest bone, which the avatar does not map as Chest: it is the neck's
            // parent. Hanging the flames on any other bone lets them slide off the thrusters when the body bends to aim.
            Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            _chest = neck != null ? neck.parent : animator.GetBoneTransform(HumanBodyBones.Chest);
        }

        private Animator FindAnimator()
        {
            if (_animator == null)
            {
                _animator = GetComponent<Animator>();
                _animator = _animator != null ? _animator : GetComponentInChildren<Animator>();
                _hasFloatRate = _animator != null && System.Array.Exists(_animator.parameters, p => p.nameHash == Animations.Humanoid.FloatRate);
            }

            return _animator;
        }

        /// <summary>Slows the floating clip's legs while the body hovers, and puts them back at its normal rate when it doesn't.</summary>
        private void SteadyHoverLegs(bool hovering)
        {
            if (FindAnimator() != null && _hasFloatRate)
            {
                _animator.SetFloat(Animations.Humanoid.FloatRate, hovering ? HoverFloatRate : 1f);
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            // Switched on, the pilot flames show even on a deck, so the wearer can see it is on (owner, 2026-12-20); it only burns
            // harder while it is flying a floating body.
            bool on = _gear != null && _gear.IsSpawned && _gear.JetpackOn;
            bool inUse = on && _body != null && _body.Snapshot.IsFloating;
            Track(dt, inUse);
            if (!on && !_wasOn)
            {
                return;
            }

            _wasOn = on;
            SteadyHoverLegs(on && _body != null && _body.Snapshot.IsHovering);
            FindChest();
            Vector3 flat = new(_acceleration.x, 0f, _acceleration.z);
            float thrust = inUse ? flat.magnitude : 0f;
            _burn = Mathf.MoveTowards(_burn, Mathf.Clamp01(thrust / Mathf.Max(0.01f, _fullThrust)), dt * 6f);
            Flames(on);
        }

        private void OnDisable()
        {
            _burn = 0f;
            _tracking = false;
            Douse();
        }

        /// <summary>The body's planar velocity and acceleration, smoothed over a tenth of a second or so.</summary>
        private void Track(float dt, bool inUse)
        {
            Vector3 position = transform.position;
            Vector3 velocity = (position - _lastPosition) / dt;
            velocity.y = 0f;
            _lastPosition = position;
            bool teleported = velocity.sqrMagnitude > MaxTrackedSpeed * MaxTrackedSpeed;
            if (!inUse || teleported || !_tracking)
            {
                // Not flying, a teleport, or the first frame of a burn: take the speed as it is, with no push in it, so a
                // jump in position never reads as thrust.
                _velocity = teleported ? Vector3.zero : velocity;
                _acceleration = Vector3.zero;
                _tracking = inUse && !teleported;
                return;
            }

            Vector3 smoothed = Vector3.Lerp(_velocity, velocity, 1f - Mathf.Exp(-12f * dt));
            Vector3 acceleration = Vector3.ClampMagnitude((smoothed - _velocity) / dt, MaxTrackedAcceleration);
            _velocity = smoothed;
            _acceleration = Vector3.Lerp(_acceleration, acceleration, 1f - Mathf.Exp(-8f * dt));
        }

        /// <summary>A thruster's mouth and the way it points, in the chest bone's space; side -1 is the left one.</summary>
        private void Nozzle(int side, out Vector3 mouth, out Vector3 axis)
        {
            mouth = new Vector3(NozzleMouth.x * side, NozzleMouth.y, NozzleMouth.z);
            axis = new Vector3(NozzleAxis.x * side, NozzleAxis.y, NozzleAxis.z);
        }

        /// <summary>One metre in the chest bone's space (the rig's bones may be scaled).</summary>
        private float BoneMetre()
        {
            float scale = _chest.lossyScale.x;
            return Mathf.Abs(scale) > 1e-5f ? 1f / scale : 1f;
        }

        /// <summary>
        /// A flame out of each thruster: a short blue pilot while the jetpack holds the body still, growing long and white-hot
        /// with the push, flickering, and lighting what is around it.
        /// </summary>
        private void Flames(bool inUse)
        {
            if (_headless || _chest == null)
            {
                return;
            }

            if (!inUse)
            {
                Douse();
                return;
            }

            float time = Time.time;
            float flicker = 1f + (0.12f * (Mathf.PerlinNoise(time * 17f, 0.3f) - 0.5f)) + (0.05f * Mathf.Sin(time * 71f));
            _flameLength = Mathf.Lerp(_pilotLength, _fullLength, _burn) * flicker;
            float width = Mathf.Lerp(0.8f, 1.15f, _burn);
            float intensity = Mathf.Lerp(_pilotIntensity, _fullIntensity, _burn);
            Ignite(0, -1, width, 1f, intensity, 1f);
            Ignite(1, 1, width, 1f, intensity, 1f);
            // The haze comes in with the push: round a short pilot flame it only reads as a faint shell (owner, 2026-12-20).
            float haze = intensity * HaloIntensity * _burn;
            Ignite(2, -1, width * HaloWidth, HaloLength, haze, 0f);
            Ignite(3, 1, width * HaloWidth, HaloLength, haze, 0f);

            if (_glow == null)
            {
                GameObject glow = new("JetpackGlow");
                glow.transform.SetParent(_chest, false);
                _glow = glow.AddComponent<Light>();
                _glow.type = LightType.Point;
                _glow.shadows = LightShadows.None;
                _glow.range = 2.2f;
            }

            Nozzle(-1, out Vector3 left, out Vector3 leftAxis);
            Nozzle(1, out Vector3 right, out Vector3 rightAxis);
            // At the flames' tips, so it lights the back and legs below more than the head above.
            _glow.transform.localPosition = ((left + right) * 0.5f) + ((leftAxis + rightAxis).normalized * (_flameLength * BoneMetre()));
            _glow.color = _glowColor;
            _glow.intensity = _glowIntensity * Mathf.Lerp(0.15f, 1f, _burn) * flicker;
            BodyLight.Of(_glow).Switch(true);
        }

        /// <summary>Lights one of the four flame meshes on a thruster; <paramref name="core"/> 1 burns white at the heart.</summary>
        private void Ignite(int index, int side, float width, float length, float intensity, float core)
        {
            MeshRenderer flame = _flames[index];
            if (intensity <= 0.001f)
            {
                if (flame != null)
                {
                    flame.gameObject.SetActive(false);
                }

                return;
            }

            if (flame == null)
            {
                flame = CreateFlame((index < 2 ? "JetpackFlame" : "JetpackHalo") + (side < 0 ? "Left" : "Right"));
                _flames[index] = flame;
            }

            // The flame is the chest bone's child, posed in its space: wherever the bone ends up this frame (the procedural
            // body's lean and aim run after this), the flame is carried there with it, on the thruster's mouth.
            Nozzle(side, out Vector3 mouth, out Vector3 axis);
            float metre = BoneMetre();
            flame.transform.SetLocalPositionAndRotation(mouth, Quaternion.LookRotation(axis, Vector3.forward));
            flame.transform.localScale = new Vector3(_flameRadius * width, _flameRadius * width, _flameLength * length) * metre;
            _flameBlock ??= new MaterialPropertyBlock();
            _flameBlock.SetFloat(IntensityId, intensity);
            _flameBlock.SetFloat(CoreId, core);
            flame.SetPropertyBlock(_flameBlock);
            flame.gameObject.SetActive(true);
        }

        private void Douse()
        {
            foreach (MeshRenderer flame in _flames)
            {
                if (flame != null)
                {
                    flame.gameObject.SetActive(false);
                }
            }

            if (_glow != null)
            {
                BodyLight.Of(_glow).Switch(false);
            }
        }

        private MeshRenderer CreateFlame(string name)
        {
            GameObject go = new(name);
            go.transform.SetParent(_chest, false);
            go.AddComponent<MeshFilter>().sharedMesh = SharedFlameMesh();
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (Flame.Material == null)
            {
                Shader shader = Resources.Load<Shader>("Jetpack/JetpackFlame");
                if (shader != null)
                {
                    Flame.Material = new Material(shader) { name = "JetpackFlame" };
                }
            }

            renderer.sharedMaterial = Flame.Material;
            return renderer;
        }

        /// <summary>
        /// A unit flame along +z: radius 1 at the mouth, swelling a little, then drawn out to a point at z = 1 (the reference
        /// is a teardrop of thrust). uv.x runs around it, uv.y from mouth to tip; normals point out, for the shader's glow.
        /// </summary>
        private static Mesh SharedFlameMesh()
        {
            if (Flame.Mesh != null)
            {
                return Flame.Mesh;
            }

            int ring = FlameSides + 1;
            Vector3[] vertices = new Vector3[ring * (FlameRings + 1)];
            Vector3[] normals = new Vector3[vertices.Length];
            Vector2[] uv = new Vector2[vertices.Length];
            for (int r = 0; r <= FlameRings; r++)
            {
                float along = r / (float)FlameRings;
                float swell = 1f + (0.45f * Mathf.Sin(Mathf.Clamp01(along / 0.25f) * Mathf.PI * 0.5f));
                float radius = swell * Mathf.Pow(1f - along, 1.15f);
                for (int s = 0; s <= FlameSides; s++)
                {
                    float angle = s / (float)FlameSides * Mathf.PI * 2f;
                    Vector3 round = new(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                    int i = (r * ring) + s;
                    vertices[i] = (round * radius) + new Vector3(0f, 0f, along);
                    normals[i] = round;
                    uv[i] = new Vector2(s / (float)FlameSides, along);
                }
            }

            int[] triangles = new int[FlameRings * FlameSides * 6];
            int t = 0;
            for (int r = 0; r < FlameRings; r++)
            {
                for (int s = 0; s < FlameSides; s++)
                {
                    int a = (r * ring) + s;
                    int b = a + ring;
                    triangles[t++] = a;
                    triangles[t++] = b;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + 1;
                    triangles[t++] = b;
                    triangles[t++] = b + 1;
                }
            }

            Flame.Mesh = new Mesh { name = "JetpackFlame", vertices = vertices, normals = normals, uv = uv, triangles = triangles };
            Flame.Mesh.bounds = new Bounds(new Vector3(0f, 0f, 0.5f), new Vector3(3f, 3f, 1.2f));
            return Flame.Mesh;
        }

        private sealed class FlameAssets
        {
            public Material Material;
            public Mesh Mesh;
        }

    }
}
