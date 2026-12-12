using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The crystal's light, glow and hum on every peer, from its synced power band (electricity.md §8,
    /// /tg/ supermatter lights). Every reference is optional, so the stand-in prefab works without them.
    /// </summary>
    [RequireComponent(typeof(SupermatterCrystal))]
    public sealed class SupermatterCrystalView : MonoBehaviour
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField]
        private Light _light;

        [SerializeField]
        [Tooltip("Unity light intensity per /tg/ light power step (1–5).")]
        private float _intensityPerPower = 1.5f;

        [SerializeField]
        private Renderer _crystalRenderer;

        [SerializeField]
        [Tooltip("Emission strength at /tg/ light power 1; it scales with power.")]
        private float _emissionPerPower = 0.6f;

        [SerializeField]
        private AudioSource _hum;

        [SerializeField]
        [Tooltip("Plays the warning alarms; the hum's source if empty.")]
        private AudioSource _alarmSource;

        [SerializeField]
        [Tooltip("One clip per SupermatterAlarm, None first: warning, danger, emergency, delaminating (/tg/ delam_progress).")]
        private AudioClip[] _alarmClips = new AudioClip[5];

        private SupermatterCrystal _crystal;
        private MaterialPropertyBlock _block;
        private byte _shownBand = byte.MaxValue;
        private bool _shownGlow;
        private SupermatterStatus _shownStatus = (SupermatterStatus)byte.MaxValue;

        private void Awake()
        {
            _crystal = GetComponent<SupermatterCrystal>();
            _block = new MaterialPropertyBlock();
            _crystal.AlarmSounded += PlayAlarm;
        }

        private void OnDestroy()
        {
            if (_crystal != null)
                _crystal.AlarmSounded -= PlayAlarm;
        }

        private void PlayAlarm(SupermatterAlarm alarm)
        {
            int index = (int)alarm;
            AudioSource source = _alarmSource != null ? _alarmSource : _hum;
            if (source == null || _alarmClips == null || index <= 0 || index >= _alarmClips.Length || _alarmClips[index] == null)
                return;

            source.PlayOneShot(_alarmClips[index]);
        }

        private void Update()
        {
            byte band = SupermatterVisuals.PowerBand(_crystal.ApproximatePower);
            if (band == _shownBand && _crystal.IsGlowing == _shownGlow && _crystal.Status == _shownStatus)
                return;

            _shownBand = band;
            _shownGlow = _crystal.IsGlowing;
            _shownStatus = _crystal.Status;
            Apply(_crystal.ApproximatePower, _crystal.IsGlowing, _crystal.Status != SupermatterStatus.Inactive);
        }

        private void Apply(float power, bool glowing, bool active)
        {
            Color colour = SupermatterVisuals.LightColour(glowing);
            float lightPower = SupermatterVisuals.LightPower(power);

            if (_light != null)
            {
                _light.enabled = active;
                _light.color = colour;
                _light.range = SupermatterVisuals.LightRange(power);
                _light.intensity = lightPower * _intensityPerPower;
            }

            if (_crystalRenderer != null)
            {
                _crystalRenderer.GetPropertyBlock(_block);
                _block.SetColor(EmissionColorId, active ? colour * (lightPower * _emissionPerPower) : Color.black);
                _crystalRenderer.SetPropertyBlock(_block);
            }

            if (_hum != null)
            {
                _hum.volume = SupermatterVisuals.HumVolume(power);
                if (active && !_hum.isPlaying)
                    _hum.Play();
                else if (!active && _hum.isPlaying)
                    _hum.Stop();
            }
        }
    }
}
