using SS3D.Systems.Audio;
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
        [Tooltip("/tg/ sm/loops/calm.ogg, the hum while integrity holds.")]
        private AudioClip _calmHum;

        [SerializeField]
        [Tooltip("/tg/ sm/loops/delamming.ogg, the hum once damage passes 300 of 900.")]
        private AudioClip _delammingHum;

        [SerializeField]
        [Tooltip("/tg/ emitter2.ogg, played with each step's arcs.")]
        private AudioClip _zapClip;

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
        private bool _shownDelamming;
        private SupermatterStatus _shownStatus = (SupermatterStatus)byte.MaxValue;
        private float _humVolume;
        private float _alarmVolume;

        private void Awake()
        {
            _crystal = GetComponent<SupermatterCrystal>();
            _block = new MaterialPropertyBlock();
            _alarmVolume = _alarmSource != null ? _alarmSource.volume : 0f;
            _crystal.AlarmSounded += PlayAlarm;
            _crystal.ArcsDrawn += PlayZap;
        }

        private void OnDestroy()
        {
            if (_crystal != null)
            {
                _crystal.AlarmSounded -= PlayAlarm;
                _crystal.ArcsDrawn -= PlayZap;
            }
        }

        private void PlayZap()
        {
            AudioSource source = _alarmSource != null ? _alarmSource : _hum;
            if (source != null && _zapClip != null)
                source.PlayOneShot(_zapClip, SupermatterVisuals.ZapVolume);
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
            bool delamming = SupermatterVisuals.Delamming(_crystal.IntegrityPercent);
            if (band != _shownBand || _crystal.IsGlowing != _shownGlow || _crystal.Status != _shownStatus || delamming != _shownDelamming)
            {
                _shownDelamming = delamming;
                _shownBand = band;
                _shownGlow = _crystal.IsGlowing;
                _shownStatus = _crystal.Status;
                Apply(_crystal.ApproximatePower, _crystal.IsGlowing, _crystal.Status != SupermatterStatus.Inactive);
            }

            Hear();
        }

        /// <summary>These sources are the prefab's own, with no <see cref="AudioSourceOcclusion"/>: the player's ears go on here.</summary>
        private void Hear()
        {
            if (_alarmSource != null)
            {
                _alarmSource.volume = _alarmVolume * LocalHearing.Factor;
            }

            if (_hum != null)
            {
                _hum.volume = _humVolume * LocalHearing.Factor;
            }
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
                AudioClip loop = _shownDelamming && _delammingHum != null ? _delammingHum : _calmHum;
                if (loop != null && _hum.clip != loop)
                {
                    _hum.Stop();
                    _hum.clip = loop;
                }

                _humVolume = SupermatterVisuals.HumVolume(power);
                if (active && !_hum.isPlaying)
                    _hum.Play();
                else if (!active && _hum.isPlaying)
                    _hum.Stop();
            }
        }
    }
}
