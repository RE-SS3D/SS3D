using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.Rendering;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// How a <see cref="Lighter"/> looks and sounds on this client: the lid flips open, the wheel strikes, a small flame stands
    /// upright on the wick however it is held; and the lid claps shut on it. The first state seen (a late joiner) makes no sound.
    /// Runs late, once the body has posed the hand (see <see cref="SmokableVisuals"/>), or the flame would lean with it.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [RequireComponent(typeof(Lighter))]
    public sealed class LighterVisuals : MonoBehaviour, IIconPose
    {
        /// <summary>The icon's flame against the real one, across and along: a slot is small.</summary>
        private static readonly Vector2 IconFlameSize = new(1f, 0.6f);

        private const string OpenSoundId = "5166d139e96fd0e418fd36d2a6474bf8";
        private const string StrikeSoundId = "174bc2267c929d544ad7759efa5f84aa";
        private const string CloseSoundId = "da404e49cb9530a4e8b16a5a1f131a6d";

        [Header("Parts")]
        [SerializeField, Tooltip("The lid, its origin on the hinge.")]
        private Transform _lid;
        [SerializeField, Tooltip("How far it opens about its X, degrees.")]
        private float _lidOpens = 115f;
        [SerializeField] private float _lidSeconds = 0.11f;
        [SerializeField, Tooltip("Where the flame stands.")]
        private Transform _wick;
        [SerializeField, Tooltip("Seconds from the lid to the strike that lights it.")]
        private float _strikeAfter = 0.16f;

        [Header("Flame")]
        [SerializeField, Tooltip("Metres, wick to tip and middle to edge.")]
        private float _flameLength = 0.13f;
        [SerializeField] private float _flameRadius = 0.021f;

        [Header("Glow (/tg/ light range 2, power 1.3)")]
        [SerializeField] private float _glowRange = 2.4f;
        [SerializeField] private float _glowIntensity = 0.3f;
        [SerializeField] private Color _glowColor = new(1f, 0.68f, 0.35f);

        [SerializeField, Range(0f, 1f)] private float _volume = 0.5f;

        private Lighter _state;
        private Item _item;
        private Renderer _body;
        private LighterFlame _flame;
        private Light _glow;
        private bool _headless;
        private bool _stateSeen;
        private bool _shownLit;
        private bool _struck;
        [SerializeField, HideInInspector] private bool _iconLit;
        private float _litFor;
        private float _open;

        /// <summary>Open with a flame on the wick while it burns, else shut.</summary>
        public void PoseForIcon()
        {
            _lid.localRotation = Quaternion.Euler(_iconLit ? _lidOpens : 0f, 0f, 0f);
            for (int i = _wick.childCount - 1; i >= 0; i--)
            {
                DestroyImmediate(_wick.GetChild(i).gameObject);
            }

            if (_iconLit)
            {
                SmokingIconPaint.AddFlame(_wick, _flameLength * IconFlameSize.y, _flameRadius * IconFlameSize.x);
            }
        }

        private void Awake()
        {
            _state = GetComponent<Lighter>();
            _item = GetComponent<Item>();
            _body = GetComponent<Renderer>();
            _headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        }

        private void LateUpdate()
        {
            if (_headless || !_state.IsSpawned || !_state.IsClientInitialized)
            {
                return;
            }

            bool lit = _state.IsBurning;
            if (!_stateSeen)
            {
                _stateSeen = true;
                _shownLit = lit;
                _struck = lit;
                _litFor = lit ? _strikeAfter : 0f;
                _open = lit ? 1f : 0f;
            }

            if (lit != _iconLit)
            {
                _iconLit = lit;
                ItemStateIcons.Show(_item, lit ? 1 : 0);
            }

            if (lit != _shownLit)
            {
                _shownLit = lit;
                _struck = false;
                _litFor = 0f;
                Play(lit ? OpenSoundId : CloseSoundId);
            }

            _open = Mathf.MoveTowards(_open, lit ? 1f : 0f, Time.deltaTime / Mathf.Max(_lidSeconds, 0.01f));
            _lid.localRotation = Quaternion.Euler(_lidOpens * Mathf.SmoothStep(0f, 1f, _open), 0f, 0f);
            _litFor += lit ? Time.deltaTime : 0f;
            bool burns = lit && _litFor >= _strikeAfter;
            if (burns && !_struck)
            {
                _struck = true;
                Play(StrikeSoundId);
            }

            ShowFlame(burns && _item.IsShown && !RendererHiding.IsHidden(_body, RendererHiding.Reason.Stowed));
        }

        private void ShowFlame(bool shows)
        {
            if (_flame == null)
            {
                if (!shows)
                {
                    return;
                }

                _flame = new LighterFlame(_wick);
                GameObject glow = new("LighterGlow");
                glow.transform.SetParent(_wick, false);
                _glow = glow.AddComponent<Light>();
                _glow.type = LightType.Point;
                _glow.shadows = LightShadows.None;
                _glow.range = _glowRange;
                _glow.color = _glowColor;
            }

            BodyLight.Of(_glow).Switch(shows);
            if (!shows)
            {
                _flame.Hide();
                return;
            }

            // It springs up as it catches; its light dances with it a little.
            float time = Time.time;
            float caught = Mathf.Clamp01((_litFor - _strikeAfter) / 0.12f);
            float flicker = 1f + (0.24f * (Mathf.PerlinNoise(time * 7f, 0.7f) - 0.5f)) + (0.05f * Mathf.Sin(time * 31f));
            float size = Mathf.SmoothStep(0.2f, 1f, caught);
            AtmosAtlasWind.TrySampleAt(_wick.position, out Vector3 wind);
            _flame.Burn(_wick.position, _flameLength * size, _flameRadius * Mathf.Lerp(0.6f, 1f, size), wind, time, Time.deltaTime);
            _glow.transform.position = _wick.position + (Vector3.up * _flameLength);
            _glow.intensity = _glowIntensity * flicker * caught;
        }

        private void Play(string soundId)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSourceLocal(AudioType.Sfx, soundId, transform.position, null, false, _volume, Random.Range(0.97f, 1.03f), 1f, 10f);
            }
        }
    }
}
