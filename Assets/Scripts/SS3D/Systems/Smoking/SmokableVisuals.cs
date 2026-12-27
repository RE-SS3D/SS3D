using FishNet.Object;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// How a <see cref="Smokable"/> looks on this client: it gets shorter as it burns (<see cref="BurningMesh"/>), its ember
    /// breathes and flares while someone pulls on it, and smoke comes off it (<see cref="SmokeCloud"/>). Put away where no one sees
    /// it, it shows none of that and burns on.
    /// </summary>
    /// <remarks>
    /// Runs late: until the procedural body has posed in LateUpdate, the hand and the head are where the Animator underneath has
    /// them, and smoke would rise from there.
    /// </remarks>
    [DefaultExecutionOrder(1000)]
    [RequireComponent(typeof(Smokable))]
    public sealed class SmokableVisuals : MonoBehaviour, IIconPose
    {
        /// <summary>Lengths its icon is drawn in as it burns down.</summary>
        private const int IconLengths = 8;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        /// <summary>How fast the shown length follows the burnt share, a second: the share comes in small steps.</summary>
        private const float BurnFollow = 0.25f;

        [Header("Burning down")]
        [SerializeField, Tooltip("The mesh with ash and ember at its lit end; the unlit one is the MeshFilter's.")]
        private Mesh _burning;
        [SerializeField] private Material[] _burningMaterials;
        [SerializeField, Tooltip("Which material slot of the burning mesh glows.")]
        private int _emberSlot;
        [SerializeField, Tooltip("Metres of ash and ember at the lit end.")]
        private float _tipLength = 0.018f;
        [SerializeField, Tooltip("Metres left when it has burnt out: its butt's length.")]
        private float _shortest = 0.058f;
        [SerializeField, Tooltip("The point the lips hold, its Z out of the mouth (MouthPresenter).")]
        private Transform _mouthSocket;

        [Header("Ember")]
        [SerializeField] private Color _emberColor = new(1f, 0.38f, 0.1f);
        [SerializeField, Tooltip("Glow left alone, and while pulled on.")]
        private Vector2 _emberGlow = new(1.3f, 4.5f);
        [SerializeField] private Color _coldColor = new(0.3f, 0.28f, 0.27f);
        [SerializeField, Tooltip("Metres its light reaches (/tg/ light range 1), and its strength alone and pulled on.")]
        private float _lightRange = 1.1f;
        [SerializeField] private Vector2 _lightIntensity = new(0.12f, 0.45f);

        [Header("Smoke")]
        [SerializeField, Tooltip("1 for a cigarette; a cigar's is thicker.")]
        private float _smokeScale = 1f;

        private Smokable _state;
        private Item _item;
        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private Mesh _shaped;
        private BurningMesh _shape;
        private MaterialPropertyBlock _block;
        private Light _light;
        private SmokeCloud _cloud;
        private float _shownBurnt = -1f;
        private float _pull;
        private bool _headless;
        [SerializeField, HideInInspector] private bool _iconLit;
        [SerializeField, HideInInspector] private int _iconBurnt;

        /// <summary>The point the lips hold, its Z out of the mouth.</summary>
        public Transform MouthSocket => _mouthSocket;

        /// <summary>The middle of the ember now, in the item's own axes: where its smoke comes from.</summary>
        public Vector3 Tip => new(0f, 0f, (_shape != null ? FrontAt(Mathf.Max(0f, _shownBurnt)) : WholeFront) - (_tipLength * 0.3f));

        private float WholeFront => GetComponent<MeshFilter>().sharedMesh is { } mesh ? mesh.bounds.max.z : 0f;

        /// <summary>Shows it burnt down by <paramref name="burnt"/>, 0 to 1, with the ember <paramref name="lit"/> or cold.</summary>
        internal void ShowBurnt(float burnt, bool lit, float pull)
        {
            if (_shape == null)
            {
                _filter = GetComponent<MeshFilter>();
                _renderer = GetComponent<MeshRenderer>();
                _shape = new BurningMesh(_burning.vertices, _tipLength);
                _shaped = Instantiate(_burning);
                _shaped.name = _burning.name + " (burning)";
                _shaped.MarkDynamic();
                _filter.sharedMesh = _shaped;
                _renderer.sharedMaterials = _burningMaterials;
                _block = new MaterialPropertyBlock();
                _shownBurnt = -1f;
            }

            if (Mathf.Abs(burnt - _shownBurnt) > 0.0005f)
            {
                _shownBurnt = burnt;
                _shaped.vertices = _shape.Shape(FrontAt(burnt));
                _shaped.RecalculateBounds();
            }

            // It breathes a little left alone, and flares while pulled on.
            float alone = _emberGlow.x * (0.85f + (0.3f * Mathf.PerlinNoise(Time.time * 1.3f, 0.3f)));
            _block.SetColor(EmissionId, lit ? _emberColor * Mathf.Lerp(alone, _emberGlow.y, pull) : Color.black);
            _block.SetColor(ColorId, lit ? Color.white : _coldColor);
            _renderer.SetPropertyBlock(_block, _emberSlot);
        }

        /// <summary>As short as it has burnt, its end glowing while it is lit and grey once it is out.</summary>
        public void PoseForIcon()
        {
            if (!_iconLit && _iconBurnt == 0)
            {
                return;
            }

            ShowBurnt(_iconBurnt / (float)IconLengths, _iconLit, 0f);

            // Framed as if it were whole, or the picture would zoom in on it and make it fat instead of short.
            _shaped.bounds = _burning.bounds;
            Material[] materials = _renderer.sharedMaterials;
            materials[_emberSlot] = _iconLit ? SmokingIconPaint.Ember : SmokingIconPaint.Ash;
            _renderer.sharedMaterials = materials;
            _renderer.SetPropertyBlock(null, _emberSlot);
        }

        private void ShowIcon(bool lit)
        {
            int burnt = Mathf.FloorToInt(_state.Burnt * IconLengths);
            if (lit != _iconLit || burnt != _iconBurnt)
            {
                _iconLit = lit;
                _iconBurnt = burnt;
                ItemStateIcons.Show(_item, (burnt * 2) + (lit ? 1 : 0));
            }
        }

        private float FrontAt(float burnt) => Mathf.Lerp(_shape.Front, _shape.Rear + _shortest, burnt);

        private void Awake()
        {
            _state = GetComponent<Smokable>();
            _item = GetComponent<Item>();
            _headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
            _state.BreathShown += ShowBreath;
        }

        private void OnDestroy()
        {
            _state.BreathShown -= ShowBreath;
            if (_cloud != null)
            {
                _cloud.Leave();
            }

            if (_shaped != null)
            {
                Destroy(_shaped);
            }
        }

        private void LateUpdate()
        {
            // A copy that never spawns (the inventory icon's preview clone) stays as it was posed.
            if (_headless || !_state.IsSpawned || !_state.IsClientInitialized)
            {
                return;
            }

            bool lit = _state.IsLit;
            ShowIcon(lit);

            // Never lit, it keeps the mesh and materials every other one shares. Once shown burning it goes on to be shown cold.
            if (!lit && _state.Burnt <= 0f && _shape == null)
            {
                return;
            }

            _pull = Mathf.MoveTowards(_pull, _state.IsPulled ? 1f : 0f, Time.deltaTime / (_state.IsPulled ? 0.15f : 0.5f));
            float burnt = _shownBurnt < 0f ? _state.Burnt : Mathf.MoveTowards(_shownBurnt, _state.Burnt, BurnFollow * Time.deltaTime);
            ShowBurnt(burnt, lit, _pull);
            bool shows = lit && _item.IsShown && !RendererHiding.IsHidden(_renderer, RendererHiding.Reason.Stowed);
            ShowLight(shows);
            if (shows && EnsureCloud())
            {
                // Pulled on, most of its smoke goes the other way.
                _cloud.Smoulder(transform.TransformPoint(Tip), Mathf.Lerp(1f, 0.3f, _pull));
            }
        }

        private void ShowBreath(NetworkObject body, float strength, bool isCough)
        {
            if (body == null || _headless || !EnsureCloud())
            {
                return;
            }

            _cloud.Exhale(() => body != null && MouthPresenter.TryGetLips(body, out Vector3 lips, out Vector3 ahead) ? (lips, ahead) : null,
                strength, isCough);
        }

        private bool EnsureCloud()
        {
            if (_cloud == null)
            {
                _cloud = SmokeCloud.Create(_smokeScale);
            }

            return _cloud != null;
        }

        private void ShowLight(bool shows)
        {
            if (_light == null)
            {
                if (!shows)
                {
                    return;
                }

                GameObject glow = new("EmberGlow");
                glow.transform.SetParent(transform, false);
                _light = glow.AddComponent<Light>();
                _light.type = LightType.Point;
                _light.shadows = LightShadows.None;
                _light.range = _lightRange;
                _light.color = _emberColor;
            }

            _light.transform.localPosition = Tip + (Vector3.forward * 0.025f);
            _light.intensity = Mathf.Lerp(_lightIntensity.x, _lightIntensity.y, _pull);
            BodyLight.Of(_light).Switch(shows);
        }
    }
}
