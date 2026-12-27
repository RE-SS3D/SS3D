using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.Rendering;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// How a <see cref="WeldingTool"/> looks and sounds on this client: while lit, a flickering blue-white flame at the
    /// nozzle, like a jetpack thruster's in small, with a little light round it, and /tg/'s igniter click going on and off.
    /// A welder stored out of sight, or held by a body stowed in a locker or a pipe, shows nothing and stays lit.
    /// </summary>
    /// <remarks>
    /// Watches the synced state rather than a change callback: the first state seen (a late joiner) shows with no click.
    /// </remarks>
    [RequireComponent(typeof(WeldingTool))]
    public sealed class WeldingToolVisuals : MonoBehaviour, IIconPose
    {
        private const float ClickMinRange = 1f;
        private const float ClickMaxRange = 10f;

        /// <summary>The soft haze round the flame, against the flame itself.</summary>
        private const float HaloWidth = 2.4f;
        private const float HaloLength = 1.15f;
        private const float HaloIntensity = 0.3f;

        [Header("Parts")]
        [Tooltip("The torch's mouth; its +z is the way the flame goes.")]
        [SerializeField] private Transform _nozzle;
        [Tooltip("The body mesh; while a container hides it, there is no flame.")]
        [SerializeField] private Renderer _body;

        [Header("Flame")]
        [SerializeField] private float _flameLength = 0.19f;
        [Tooltip("Flame radius at the nozzle, metres.")]
        [SerializeField] private float _flameRadius = 0.024f;
        [SerializeField] private float _flameIntensity = 2f;

        [Header("Glow (/tg/ light_range 2)")]
        [SerializeField] private float _glowRange = 2f;
        [SerializeField] private float _glowIntensity = 0.8f;
        [SerializeField] private Color _glowColor = new(0.55f, 0.8f, 1f);

        [Header("Click")]
        [SerializeField, Range(0f, 1f)] private float _volume = 0.5f;

        private WeldingTool _state;
        private Item _item;
        private MeshRenderer _flame;
        private MeshRenderer _halo;
        private Light _glow;
        private MaterialPropertyBlock _block;
        private bool _headless;
        private bool _stateSeen;
        private bool _shownLit;

        /// <summary>A flame shows at the nozzle now (never on a headless server).</summary>
        public bool ShowsFlame => _flame != null && _flame.gameObject.activeSelf;

        /// <summary>Without the flame.</summary>
        public void PoseForIcon()
        {
            for (int i = _nozzle.childCount - 1; i >= 0; i--)
            {
                DestroyImmediate(_nozzle.GetChild(i).gameObject);
            }
        }

        private void Awake()
        {
            _state = GetComponent<WeldingTool>();
            _item = GetComponent<Item>();
            _headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        }

        private void LateUpdate()
        {
            // A copy that never spawns (the inventory icon's preview clone) must not burn.
            if (!_state.IsSpawned || !_state.IsClientInitialized)
            {
                return;
            }

            bool lit = _state.IsSwitchedOn;
            if (_stateSeen && lit != _shownLit)
            {
                PlayClick(lit);
            }

            _stateSeen = true;
            _shownLit = lit;
            if (lit && !_headless && !IsOutOfView())
            {
                Burn();
            }
            else
            {
                Douse();
            }
        }

        private void OnDisable()
        {
            _stateSeen = false;
            Douse();
        }

        /// <summary>Stored where no one sees it, or held by a stowed body, whose stow hides the body mesh and not the flame's.</summary>
        private bool IsOutOfView() =>
            (_item != null && !_item.IsShown) || (_body != null && RendererHiding.IsHidden(_body, RendererHiding.Reason.Stowed));

        private void Burn()
        {
            if (_flame == null)
            {
                _flame = FlameCone.Create(_nozzle, "WelderFlame");
                _halo = FlameCone.Create(_nozzle, "WelderHalo");
                GameObject glow = new("WelderGlow");
                glow.transform.SetParent(_nozzle, false);
                _glow = glow.AddComponent<Light>();
                _glow.type = LightType.Point;
                _glow.shadows = LightShadows.None;
                _block = new MaterialPropertyBlock();
            }

            // Scales are in metres whatever the item's own scale.
            float scale = _nozzle.lossyScale.z;
            float metre = Mathf.Abs(scale) > 1e-5f ? 1f / scale : 1f;
            float time = Time.time;
            float flicker = 1f + (0.2f * (Mathf.PerlinNoise(time * 17f, 0.7f) - 0.5f)) + (0.06f * Mathf.Sin(time * 71f));
            float length = _flameLength * flicker;
            _flame.transform.localScale = new Vector3(_flameRadius, _flameRadius, length) * metre;
            _halo.transform.localScale = new Vector3(_flameRadius * HaloWidth, _flameRadius * HaloWidth, length * HaloLength) * metre;
            FlameCone.Feed(_flame, _block, _flameIntensity, 1f);
            FlameCone.Feed(_halo, _block, _flameIntensity * HaloIntensity, 0f);
            _glow.transform.localPosition = new Vector3(0f, 0f, length * metre);
            _glow.range = _glowRange;
            _glow.color = _glowColor;
            _glow.intensity = _glowIntensity * flicker;
            SetBurning(true);
        }

        private void Douse()
        {
            if (_flame != null)
            {
                SetBurning(false);
            }
        }

        private void SetBurning(bool burning)
        {
            _flame.gameObject.SetActive(burning);
            _halo.gameObject.SetActive(burning);
            BodyLight.Of(_glow).Switch(burning);
        }

        private void PlayClick(bool lit)
        {
            if (!SubSystems.TryGet(out AudioSubSystem audio))
            {
                return;
            }

            audio.PlayAudioSourceLocal(AudioType.Sfx,
                lit ? CombatAudioTrackIds.FlameIgnite : CombatAudioTrackIds.FlameExtinguish, transform.position, null, false,
                _volume, SoundPitch.Vary(), ClickMinRange, ClickMaxRange);
        }
    }
}
