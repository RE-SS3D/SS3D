using System.Collections;
using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Gravity
{
    /// <summary>
    /// The generator's look and sound on every client, from its synced state (design gravity.md §5). /tg/'s sprite lights
    /// its strips while it is on or its charge moves, and draws the core overlay by charge: a crackle, a glow, a ring
    /// forming, the full ring. Here the pillars' emission strips light the same way, and the core between them is three
    /// rings of charge round a black hole that bends the scene behind it (the <c>SS3D/Gravity</c> shaders). They build with the
    /// charge, as /tg/'s overlays do: nothing to 20 %, then each ring draws its arc in turn, the gimbal turns faster, the
    /// black hole forms and the light comes up, all full at 100 %. The hum is /tg/'s <c>gravgen</c> looping sound while it
    /// gives gravity; the pulse is its <c>empulse.ogg</c>. Every reference is optional.
    /// </summary>
    [RequireComponent(typeof(GravityGenerator))]
    public sealed class GravityGeneratorView : MonoBehaviour
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int FillId = Shader.PropertyToID("_Fill");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int FlickerId = Shader.PropertyToID("_Flicker");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int PacketsId = Shader.PropertyToID("_Packets");
        private static readonly int FlowId = Shader.PropertyToID("_Flow");
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int LensId = Shader.PropertyToID("_Lens");
        private static readonly int CoreId = Shader.PropertyToID("_Core");

        private const float HumVolume = 0.7f;
        private const float HumMinRange = 3f;
        private const float HumMaxRange = 25f;
        private const float PulseVolume = 0.8f;
        private const float PulseMaxRange = 30f;

        /// <summary>Charge a second the shown charge moves toward the real one: /tg/'s 2 every 2 s, caught up quickly.</summary>
        private const float ChargeFollowRate = 6f;

        /// <summary>A jump in charge bigger than this (the <c>gravity</c> command's) shows at once; the machine steps by 2.</summary>
        private const float ChargeSnapGap = 10f;

        [SerializeField]
        private Renderer _renderer;

        [SerializeField]
        [Tooltip("The renderer's material slot with the glowing strips (Palette05 Emission).")]
        private int _stripMaterialIndex = -1;

        [SerializeField]
        private Color _stripEmission = new(1.15f, 1.1f, 0.95f);

        [SerializeField]
        [Tooltip("Turns the rings as one, slowly, about the vertical.")]
        private Transform _gimbal;

        [SerializeField]
        [Tooltip("The rings, outermost first. Each draws its arc in turn as the charge builds.")]
        private Renderer[] _rings = new Renderer[0];

        [SerializeField]
        [Tooltip("Each ring's tumble: an axis in its own frame, its length degrees a second at full charge.")]
        private Vector3[] _ringTumble = new Vector3[0];

        [SerializeField]
        private Renderer _well;

        [SerializeField]
        private Light _light;

        [SerializeField]
        [Tooltip("Unity light intensity at full charge.")]
        private float _fullLightIntensity = 2.5f;

        [SerializeField]
        [Tooltip("Degrees a second the gimbal turns at full charge.")]
        private float _gimbalSpin = 25f;

        [SerializeField]
        [Tooltip("Ring brightness at the first glimmer and at full charge.")]
        private Vector2 _ringIntensity = new(1.2f, 3f);

        [SerializeField]
        [Tooltip("A ring's half width for each metre of its radius, so the inner ones are finer.")]
        private float _ringWidthPerMetre = 0.05f;

        [SerializeField]
        [Tooltip("How far the black hole has formed at full charge (1 whole), and its glow.")]
        private float _fullFormed = 1f;

        [SerializeField]
        private float _fullCore = 5f;

        private GravityGenerator _generator;
        private MaterialPropertyBlock _block;
        private Coroutine _hum;
        private float _shownCharge = -1f;
        private bool _shownFalling;
        private int _shownLit = -1;
        private int _shownOn = -1;

        private void Awake()
        {
            _generator = GetComponent<GravityGenerator>();
            _block = new MaterialPropertyBlock();
            _generator.Pulsed += PlayPulse;
        }

        private void OnDestroy()
        {
            if (_generator != null)
                _generator.Pulsed -= PlayPulse;
        }

        private void Update()
        {
            if (!_generator.IsSpawned)
                return;

            GravityGeneratorState state = _generator.State;
            int lit = GravityGeneratorRules.LightsOn(state) ? 1 : 0;
            int on = state.On ? 1 : 0;

            if (lit != _shownLit)
                ShowStrips(lit == 1);

            if (on != _shownOn)
            {
                // The first look at a running generator joins the hum mid-loop.
                bool first = _shownOn < 0;
                _shownOn = on;
                SetHum(on == 1, !first);
            }

            // The first look and a forced jump snap to the charge; otherwise the core grows and fades smoothly between steps.
            float charge = _shownCharge < 0f || Mathf.Abs(state.Charge - _shownCharge) > ChargeSnapGap
                ? state.Charge
                : Mathf.MoveTowards(_shownCharge, state.Charge, ChargeFollowRate * Time.deltaTime);
            bool falling = state.Charging == GravityChargeState.Discharging;
            if (!Mathf.Approximately(charge, _shownCharge) || falling != _shownFalling)
                ShowCore(charge, falling);

            Turn(GravityGeneratorRules.CoreLevel(_shownCharge));
        }

        private void ShowStrips(bool lit)
        {
            _shownLit = lit ? 1 : 0;
            if (_renderer == null || _stripMaterialIndex < 0)
                return;

            _renderer.GetPropertyBlock(_block, _stripMaterialIndex);
            _block.SetColor(EmissionColorId, lit ? _stripEmission : Color.black);
            _renderer.SetPropertyBlock(_block, _stripMaterialIndex);
        }

        private void ShowCore(float charge, bool falling)
        {
            _shownCharge = charge;
            _shownFalling = falling;
            float level = GravityGeneratorRules.CoreLevel(charge);
            // Dropouts while the core is weak, and more of them while it runs down.
            float flicker = falling ? 0.7f : 0.6f * (1f - level);

            for (int i = 0; i < _rings.Length; i++)
            {
                Renderer ring = _rings[i];
                if (ring == null)
                    continue;

                float fill = GravityGeneratorRules.RingFill(level, i);
                ring.gameObject.SetActive(fill > 0f);
                if (fill <= 0f)
                    continue;

                ring.GetPropertyBlock(_block);
                _block.SetFloat(FillId, fill);
                _block.SetFloat(WidthId, _ringWidthPerMetre * ring.transform.localScale.x);
                _block.SetFloat(IntensityId, Mathf.Lerp(_ringIntensity.x, _ringIntensity.y, level));
                _block.SetFloat(FlickerId, flicker);
                _block.SetFloat(SeedId, i * 0.37f);
                _block.SetFloat(PacketsId, 2f + i);
                _block.SetFloat(FlowId, (i % 2 == 0 ? 0.35f : -0.5f) * (0.4f + level));
                ring.SetPropertyBlock(_block);
            }

            if (_well != null)
            {
                _well.gameObject.SetActive(level > 0f);
                if (level > 0f)
                {
                    _well.GetPropertyBlock(_block);
                    // The hole opens as the charge climbs, quickly at first; its disc glows from the first glimmer.
                    _block.SetFloat(LensId, _fullFormed * Mathf.Sqrt(Mathf.InverseLerp(0.15f, 1f, level)));
                    _block.SetFloat(CoreId, _fullCore * level * (falling ? 0.8f : 1f));
                    _well.SetPropertyBlock(_block);
                }
            }

            if (_light != null)
            {
                _light.enabled = level > 0f;
                _light.intensity = _fullLightIntensity * level;
            }
        }

        /// <summary>The gimbal turns and each ring tumbles about its own axis, faster as the charge builds.</summary>
        private void Turn(float level)
        {
            if (level <= 0f)
                return;

            float pace = Mathf.Lerp(0.15f, 1f, level) * Time.deltaTime;
            if (_gimbal != null)
                _gimbal.Rotate(0f, _gimbalSpin * pace, 0f, Space.Self);

            for (int i = 0; i < _rings.Length && i < _ringTumble.Length; i++)
            {
                if (_rings[i] != null && _ringTumble[i] != Vector3.zero)
                    _rings[i].transform.Rotate(_ringTumble[i].normalized, _ringTumble[i].magnitude * pace, Space.Self);
            }
        }

        private void SetHum(bool on, bool withEnds)
        {
            if (!SubSystems.TryGet(out AudioSubSystem audio) || _generator.NetworkObject == null)
                return;

            if (_hum != null)
            {
                StopCoroutine(_hum);
                _hum = null;
            }

            if (on)
            {
                _hum = StartCoroutine(Hum(audio, withEnds));
                return;
            }

            audio.StopAudioSourceLocal(_generator.NetworkObject);
            if (withEnds)
                Play(audio, GravityGeneratorAudioTrackIds.HumEnd, false);
        }

        /// <summary>/tg/ <c>/datum/looping_sound/gravgen</c>: the start clip, then the running clip looped.</summary>
        private IEnumerator Hum(AudioSubSystem audio, bool withStart)
        {
            AudioSource start = withStart ? Play(audio, GravityGeneratorAudioTrackIds.HumStart, false) : null;
            if (start != null && start.clip != null)
                yield return new WaitForSeconds(start.clip.length);

            Play(audio, GravityGeneratorAudioTrackIds.Hum, true);
            _hum = null;
        }

        private AudioSource Play(AudioSubSystem audio, string clipId, bool loop) =>
            audio.PlayAudioSourceLocal(AudioType.Sfx, clipId, _generator.FieldCentre, _generator.NetworkObject, loop,
                HumVolume, 1f, HumMinRange, HumMaxRange);

        private void PlayPulse()
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSourceLocal(AudioType.Sfx, GravityGeneratorAudioTrackIds.Pulse, _generator.FieldCentre,
                    _generator.NetworkObject, false, PulseVolume, Random.Range(0.9f, 1.1f), HumMinRange, PulseMaxRange);
            }
        }
    }
}
