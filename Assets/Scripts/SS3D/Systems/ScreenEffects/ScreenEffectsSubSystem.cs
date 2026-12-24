using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Rendering.URP;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Entities.Events;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Gravity;
using SS3D.Systems.Screens;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace SS3D.Systems.ScreenEffects
{
    /// <summary>
    /// Drives the diegetic screen-space feedback described in the main HUD design doc (§5) and the
    /// "Screen-Space Effect" mockups: ambient temperature, fire/freezing, low oxygen, dying, blood loss,
    /// concussion and unconsciousness, plus momentary melee hit flash and blast flash.
    ///
    /// Health drives dying/blood-loss/oxy/concussion/unconscious and hit flash via
    /// <c>HealthScreenEffectMapper</c> / <see cref="TriggerHitFlash"/>. Blast flash via
    /// <see cref="TriggerBlastFlash"/>. Dying also pulses Dual Kawase through the same
    /// <see cref="UiBackdropBlurContext"/> as machine UI (max of channels). Temperature and
    /// fire/frost remain debug/console-only until atmospherics wires them.
    /// </summary>
    [ProcessScoped("screen effect passes built once per process")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0004:Don't use uGUI or TextMeshPro", Justification = "Existing uGUI/TMP surface, grandfathered: replace it with UI Toolkit, don't extend it (AGENTS.md).")]
    public sealed class ScreenEffectsSubSystem : SubSystem
    {
        // Bootstrapped by SystemsBootstrap (process-wide DDOL).

        private const float HitFlashAttack = 0.03f;
        private const float HitFlashDecay = 0.35f;
        private const float BlastFlashAttack = 0.04f;
        private const float BlastFlashDecay = 0.65f;
        private const float BlastFlashPeakExposure = 6f;
        private const float WhiteoutAttack = 0.12f;
        /// <summary>Exposure boost (EV) at the white-out's peak: enough to burn the frame to white.</summary>
        private const float WhiteoutPeakExposure = 9f;
        private const float RoomLightPollInterval = 0.25f;
        /// <summary>Saturation points per second the room-light term moves, so a doorway crossfades.</summary>
        private const float RoomLightFadeSpeed = 120f;

        /// <summary><see cref="ScreenEffectType.Scorching"/> starts where <see cref="ScreenEffectType.HotRoom"/> peaks.</summary>
        public const float ScorchingStartKelvin = 363.15f;

        /// <summary>Full <see cref="ScreenEffectType.Scorching"/>; a plasma burn runs well past this.</summary>
        public const float ScorchingFullKelvin = 1500f;

        /// <summary>Scorching comes on almost at once and lingers as the air cools.</summary>
        private const float ScorchingRiseRate = 8f;
        private const float ScorchingFallRate = 0.5f;

        /// <summary>How fast the body "settles" into a heat level; the gap to the current level is the onset shock.</summary>
        private const float HeatSettleRate = 0.6f;

        /// <summary><see cref="ScreenEffectType.HeavyGravity"/> slams in as you step into the field and eases off as you leave.</summary>
        private const float HeavyGravityRiseRate = 4f;
        private const float HeavyGravityFallRate = 1.2f;

        /// <summary>As for heat: the gap between the field now and the field the body has settled into is the onset slam.</summary>
        private const float HeavyGravitySettleRate = 0.7f;

        /// <summary>The lens bulge at most, so a strong onset never folds the view.</summary>
        private const float MaxLensDistortion = 0.8f;

        /// <summary>Seconds a full <see cref="ScreenEffectType.Trip"/> takes to turn every colour one way, back and the other way.</summary>
        private const float TripHueSeconds = 24f;

        private readonly Dictionary<ScreenEffectType, float> _targetIntensity = new();
        private readonly Dictionary<ScreenEffectType, float> _currentIntensity = new();

        private Vignette _vignette;
        private ChromaticAberration _chromaticAberration;
        private ColorAdjustments _colorAdjustments;
        private DepthOfField _depthOfField;
        private LensDistortion _lensDistortion;

        private readonly List<ScreenParticle> _emberParticles = new();
        private readonly List<ScreenParticle> _frostParticles = new();

        private float _hitFlashTimer = -1f;
        private float _blastFlashTimer = -1f;
        private float _blastFlashStrength = 1f;
        private float _blastFlashDecay = BlastFlashDecay;
        private float _whiteoutTimer = -1f;
        private float _whiteoutSeconds;
        private float _uiBackdropBlurTarget;
        private float _uiBackdropBlurCurrent;
        private float _healthBackdropBlurCurrent;
        private bool _debugOverrideActive;
        private Transform _heatProbe;
        private float _heatSettled;
        private bool _gameplayFeedbackSuppressed;
        private GameObject _viewTarget;
        private HumanoidLivingController _viewBody;
        private float _gravitySettled;
        private float _nextRoomLightPoll;
        private float _roomSaturationTarget;
        private float _roomSaturationCurrent;

        /// <summary>
        /// When true, health/atmos mappers must not call <see cref="SetEffect"/> for their channels —
        /// F2 / <c>screeneffect</c> owns intensities until the override is cleared.
        /// </summary>
        public bool IsDebugOverrideActive => _debugOverrideActive;

        public void SetDebugOverrideActive(bool active)
        {
            _debugOverrideActive = active;
        }

        /// <summary>
        /// When true, all gameplay-driven feedback (health, atmos, hit/blast flashes) is hidden
        /// immediately, but the authored targets are kept so the effects fade back in when the
        /// suppression ends. The map editor sets this while it is open: the editor camera must
        /// not carry the in-body camera's damage overlay. UI backdrop blur stays independent.
        /// </summary>
        public bool IsGameplayFeedbackSuppressed => _gameplayFeedbackSuppressed;

        public void SetGameplayFeedbackSuppressed(bool suppressed)
        {
            if (_gameplayFeedbackSuppressed == suppressed)
            {
                return;
            }

            _gameplayFeedbackSuppressed = suppressed;
            if (!suppressed)
            {
                return;
            }

            foreach (ScreenEffectType type in _targetIntensity.Keys)
            {
                _currentIntensity[type] = 0f;
            }

            _hitFlashTimer = -1f;
            _blastFlashTimer = -1f;
            _whiteoutTimer = -1f;
            _healthBackdropBlurCurrent = 0f;
            _roomSaturationCurrent = 0f;
            _gravitySettled = 0f;
        }

        private sealed class ScreenParticle
        {
            public RectTransform Rect;
            public Image Image;
            public float XFraction;
            public float Period;
            public float PhaseOffset;
        }

        protected override void OnAwake()
        {
            base.OnAwake();

            foreach (ScreenEffectType type in Enum.GetValues(typeof(ScreenEffectType)))
            {
                _targetIntensity[type] = 0f;
                _currentIntensity[type] = 0f;
            }

            BuildVolume();
            BuildParticles();

            AddHandle(UpdateEvent.AddListener(HandleUpdate));
            AddHandle(LocalPlayerObjectChanged.AddListener(HandlePlayerObjectChanged));
        }

        private void HandlePlayerObjectChanged(ref EventContext context, in LocalPlayerObjectChanged e)
        {
            _viewTarget = e.PlayerHasObject ? e.PlayerObject : null;
            _viewBody = _viewTarget != null && _viewTarget.TryGetComponent(out HumanoidLivingController body) ? body : null;
            _nextRoomLightPoll = 0f;
        }

        /// <summary>
        /// The room light's pull on saturation where the local player (body or ghost) stands: a sodium room greys
        /// the view while it is lit Normal (screen-effects.md, Room light). Polled, not resolved every frame.
        /// </summary>
        private void PollRoomLight(float time)
        {
            if (time < _nextRoomLightPoll)
            {
                return;
            }

            _nextRoomLightPoll = time + RoomLightPollInterval;
            _roomSaturationTarget = 0f;
            if (_viewTarget == null || !SubSystems.TryGet(out AreaSubSystem areas)
                || !areas.TryResolveAreaIdForWorldPosition(_viewTarget.transform.position, out AreaId areaId)
                || !areas.TryGetLightingState(areaId, out AreaLightingState state))
            {
                return;
            }

            areas.TryGetLightProfileId(areaId, out string profileId);
            _roomSaturationTarget = LightProfiles.ViewSaturationOffset(state, profileId);
        }

        protected override void OnDestroyed()
        {
            UiBackdropBlurContext.Intensity = 0f;
            UiBackdropBlurContext.BlackoutIntensity = 0f;
            AtmosRenderContext.PlayerHeatHaze = 0f;
            base.OnDestroyed();
        }

        /// <summary>
        /// 0..1 on a log scale, so the step from 400 K to 800 K reads as strongly as the one from 800 K to 1500 K.
        /// </summary>
        public static float ScorchingIntensity(float kelvin)
        {
            if (kelvin <= ScorchingStartKelvin)
            {
                return 0f;
            }

            return Mathf.Clamp01(Mathf.Log(kelvin / ScorchingStartKelvin) / Mathf.Log(ScorchingFullKelvin / ScorchingStartKelvin));
        }

        /// <summary>
        /// Where <see cref="ScreenEffectType.Scorching"/> reads the air, every frame from the client atlas; null turns it off.
        /// </summary>
        public void SetHeatProbe(Transform probe)
        {
            _heatProbe = probe;
            if (probe == null && !_debugOverrideActive)
            {
                _targetIntensity[ScreenEffectType.Scorching] = 0f;
            }
        }

        /// <summary>
        /// Sets the target strength (0..1) of a sustained screen-space effect. 0 turns it off.
        /// </summary>
        public void SetEffect(ScreenEffectType type, float intensity)
        {
            _targetIntensity[type] = Mathf.Clamp01(intensity);
        }

        public float GetEffectIntensity(ScreenEffectType type)
        {
            return _targetIntensity.GetValueOrDefault(type, 0f);
        }

        /// <summary>
        /// Softens the 3D world via Dual Kawase fullscreen blur (machine UI focus, and other callers).
        /// Independent of <see cref="ScreenEffectType"/>. Composited with health-driven Kawase via max —
        /// opening a diegetic panel does not wipe a critical pulse, and vice versa.
        /// </summary>
        public void SetUiBackdropBlur(float intensity)
        {
            _uiBackdropBlurTarget = Mathf.Clamp01(intensity);
        }

        /// <summary>
        /// Fires a single sharp red flash that decays on its own - an event, not a state. Re-triggerable.
        /// </summary>
        public void TriggerHitFlash()
        {
            if (_gameplayFeedbackSuppressed)
            {
                return;
            }

            _hitFlashTimer = 0f;
        }

        /// <summary>
        /// White-hot blast flash. <paramref name="strength"/> scales vignette intensity (0..1+).
        /// </summary>
        /// <param name="length">Stretches the fade; a violent blast's flash lingers.</param>
        public void TriggerBlastFlash(float strength = 1f, float length = 1f)
        {
            if (_gameplayFeedbackSuppressed)
            {
                return;
            }

            _blastFlashTimer = 0f;
            _blastFlashStrength = Mathf.Clamp(strength, 0.05f, 1.5f);
            _blastFlashDecay = BlastFlashDecay * Mathf.Clamp(length, 0.5f, 3f);
        }

        /// <summary>
        /// Full-screen white-out (station detonation): the frame burns to white in a moment, holds, then fades
        /// back over <paramref name="seconds"/>. Same volume as the blast flash, pushed through exposure.
        /// </summary>
        public void TriggerWhiteout(float seconds = 2.5f)
        {
            if (_gameplayFeedbackSuppressed)
            {
                return;
            }

            _whiteoutTimer = 0f;
            _whiteoutSeconds = Mathf.Max(WhiteoutAttack * 2f, seconds);
        }

        private void BuildVolume()
        {
            GameObject volumeHost = new("ScreenEffectsVolume");
            volumeHost.transform.SetParent(Transform, false);

            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _vignette = profile.Add<Vignette>(true);
            _chromaticAberration = profile.Add<ChromaticAberration>(true);
            // Override only what a frame drives (HandleUpdate), so the gameplay grade's contrast and colour filter
            // stay in place under a long-lived term like the sodium room light.
            _colorAdjustments = profile.Add<ColorAdjustments>(false);
            _depthOfField = profile.Add<DepthOfField>(true);
            _lensDistortion = profile.Add<LensDistortion>(true);
            _lensDistortion.active = false;

            Volume volume = volumeHost.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            volume.weight = 1f;
            volume.sharedProfile = profile;
        }

        // Ember rise (OnFire) / frost fall (Freezing) - mirrors the drifting flecks in the "Screen-Space Effect"
        // mockup. No CanvasScaler here on purpose: positions are computed straight from Screen.width/height each
        // frame, so a stretched anchor isn't needed and there's no reference-resolution conversion to account for.
        private static readonly (float XFraction, float Period, float PhaseOffset)[] ParticleSpecs =
        {
            (0.24f, 2.1f, 0f),
            (0.47f, 2.6f, 0.4f),
            (0.68f, 1.8f, 0.9f),
            (0.84f, 2.3f, 1.3f),
        };

        private void BuildParticles()
        {
            GameObject canvasHost = new("ScreenEffectsParticles");
            canvasHost.transform.SetParent(Transform, false);

            Canvas canvas = canvasHost.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 950;

            Color emberColor = new(0.94f, 0.64f, 0.3f);
            Color frostColor = new(0.85f, 0.93f, 1f);

            foreach ((float xFraction, float period, float phaseOffset) in ParticleSpecs)
            {
                _emberParticles.Add(CreateParticle(canvasHost.transform, xFraction, period, phaseOffset, emberColor));
            }

            foreach ((float xFraction, float period, float phaseOffset) in ParticleSpecs)
            {
                _frostParticles.Add(CreateParticle(canvasHost.transform, xFraction, period, phaseOffset, frostColor));
            }
        }

        private static ScreenParticle CreateParticle(Transform parent, float xFraction, float period, float phaseOffset, Color color)
        {
            GameObject host = new("Particle");
            host.transform.SetParent(parent, false);

            Image image = host.AddComponent<Image>();
            image.color = new Color(color.r, color.g, color.b, 0f);
            image.raycastTarget = false;

            RectTransform rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(8f, 8f);

            return new ScreenParticle { Rect = rect, Image = image, XFraction = xFraction, Period = period, PhaseOffset = phaseOffset };
        }

        private static void UpdateParticles(List<ScreenParticle> particles, float intensity, bool risesUpward)
        {
            const float startOffset = 10f;
            const float travel = 140f;

            bool active = intensity > 0.001f;

            foreach (ScreenParticle particle in particles)
            {
                if (!active)
                {
                    if (particle.Image.color.a > 0f)
                    {
                        Color hidden = particle.Image.color;
                        hidden.a = 0f;
                        particle.Image.color = hidden;
                    }

                    continue;
                }

                float cycle = Mathf.Repeat(Time.time - particle.PhaseOffset, particle.Period) / particle.Period;
                float alpha = (cycle < 0.15f ? cycle / 0.15f : 1f - (cycle - 0.15f) / 0.85f) * intensity * 1.3f;
                float y = risesUpward ? startOffset + cycle * travel : Screen.height - startOffset - cycle * travel;

                particle.Rect.anchoredPosition = new Vector2(particle.XFraction * Screen.width, y);

                Color color = particle.Image.color;
                color.a = Mathf.Clamp01(alpha);
                particle.Image.color = color;
            }
        }

        private static void SwayCamera(float sway)
        {
            if (SceneRegistry<CameraFollow>.Count > 0)
            {
                SceneRegistry<CameraFollow>.All[0].Sway = sway;
            }
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            float deltaTime = Time.deltaTime;
            float time = Time.time;

            if (_gameplayFeedbackSuppressed)
            {
                foreach (ScreenEffectType type in _targetIntensity.Keys)
                {
                    _currentIntensity[type] = 0f;
                }

                _vignette.active = false;
                _chromaticAberration.active = false;
                _colorAdjustments.active = false;
                _lensDistortion.active = false;
                _roomSaturationCurrent = 0f;
                SwayCamera(0f);
                _gravitySettled = 0f;
                ApplyDepthOfField(0f);
                UpdateParticles(_emberParticles, 0f, true);
                UpdateParticles(_frostParticles, 0f, false);
                AtmosRenderContext.PlayerHeatHaze = 0f;
                _heatSettled = 0f;

                // The UI channel is not gameplay feedback — keep it live for panels opened from the
                // world, but the health-driven blur and blackout must not follow the editor camera.
                _uiBackdropBlurCurrent = Mathf.MoveTowards(
                    _uiBackdropBlurCurrent,
                    _uiBackdropBlurTarget,
                    10f * deltaTime);
                UiBackdropBlurContext.Intensity = _uiBackdropBlurCurrent;
                UiBackdropBlurContext.BlackoutIntensity = 0f;
                return;
            }

            ProbeHeat();
            ProbeGravity();
            foreach (ScreenEffectType type in _targetIntensity.Keys)
            {
                float smoothSpeed = type switch
                {
                    ScreenEffectType.Unconscious => 0.3f,
                    ScreenEffectType.Scorching => _targetIntensity[type] > _currentIntensity[type]
                        ? ScorchingRiseRate
                        : ScorchingFallRate,
                    ScreenEffectType.HeavyGravity => _targetIntensity[type] > _currentIntensity[type]
                        ? HeavyGravityRiseRate
                        : HeavyGravityFallRate,
                    _ => 3f,
                };
                _currentIntensity[type] = Mathf.MoveTowards(_currentIntensity[type], _targetIntensity[type], smoothSpeed * deltaTime);
            }

            // UI channel + health channel; Dual Kawase takes the stronger of the two.
            _uiBackdropBlurCurrent = Mathf.MoveTowards(_uiBackdropBlurCurrent, _uiBackdropBlurTarget, 10f * deltaTime);

            float vignetteIntensity = 0f;
            Color vignetteColorSum = Color.black;
            float vignetteWeightSum = 0f;
            float chromaticAberration = 0f;
            float saturation = 0f;
            float contrast = 0f;
            float blur = 0f;
            float blackoutAlpha = 0f;
            float healthKawaseTarget = 0f;

            void AddVignette(float amount, Color color)
            {
                if (amount <= 0f)
                {
                    return;
                }

                vignetteIntensity += amount;
                vignetteColorSum += color * amount;
                vignetteWeightSum += amount;
            }

            float Breathe(float period, float phaseOffset = 0f)
            {
                return (Mathf.Sin((time / period + phaseOffset) * Mathf.PI * 2f) + 1f) * 0.5f;
            }

            float Flicker(float speed, float seed)
            {
                return Mathf.PerlinNoise(time * speed, seed);
            }

            float Heartbeat(float period)
            {
                float cycle = Mathf.Repeat(time, period) / period;
                float Beat(float center, float width) => Mathf.Exp(-Mathf.Pow((cycle - center) / width, 2f) * 8f);
                return Mathf.Clamp01(Beat(0.08f, 0.05f) + Beat(0.28f, 0.06f));
            }

            float hot = _currentIntensity[ScreenEffectType.HotRoom];
            if (hot > 0f)
            {
                AddVignette(hot * (0.6f + 0.3f * Breathe(3.8f)), new Color(0.85f, 0.6f, 0.25f));
            }

            float fire = _currentIntensity[ScreenEffectType.OnFire];
            if (fire > 0f)
            {
                AddVignette(fire * (0.85f + 0.5f * Flicker(6f, 1.1f)), new Color(0.8f, 0.25f, 0.1f));
            }

            float scorching = _currentIntensity[ScreenEffectType.Scorching];
            // Onset shock: the gap between the heat now and the heat the body has settled into. A flash fire opens it
            // wide (hard blur, white glare), and it closes over a second or two as the sustained look takes over.
            _heatSettled = Mathf.MoveTowards(Mathf.Min(_heatSettled, scorching), scorching, HeatSettleRate * deltaTime);
            float heatShock = Mathf.Clamp01((scorching - _heatSettled) * 2.5f);
            float glare = 0f;
            float heatKawase = 0f;
            if (scorching > 0f)
            {
                AddVignette(scorching * (0.9f + 0.4f * Flicker(4.5f, 3.3f)) + heatShock * 0.8f, new Color(1f, 0.78f, 0.45f));
                chromaticAberration += scorching * (0.25f + 0.25f * Flicker(1.7f, 5.9f)) + heatShock * 0.6f;
                saturation += scorching * 15f;
                glare = scorching * (0.35f + 0.15f * Flicker(2.3f, 7.1f)) + heatShock * 1.5f;
                blur += scorching * 0.35f + heatShock * 0.65f;
                heatKawase = scorching * 0.15f + heatShock * 0.85f;
            }

            AtmosRenderContext.PlayerHeatHaze = Mathf.Clamp01(scorching + heatShock * 0.5f);

            float cold = _currentIntensity[ScreenEffectType.ColdRoom];
            if (cold > 0f)
            {
                AddVignette(cold * (0.6f + 0.3f * Breathe(4f)), new Color(0.35f, 0.6f, 0.85f));
                saturation -= cold * 35f;
            }

            float freezing = _currentIntensity[ScreenEffectType.Freezing];
            if (freezing > 0f)
            {
                AddVignette(freezing * (0.85f + 0.5f * Flicker(5f, 2.7f)), new Color(0.3f, 0.55f, 0.85f));
                saturation -= freezing * 55f;
            }

            // Dying first so low-oxy can yield vignette weight when critical is active.
            float dying = _currentIntensity[ScreenEffectType.DyingCritical];
            float dyingBeat = dying > 0f ? Heartbeat(1.6f) : 0f;
            Color dyingVignetteColor = new(0.5f, 0.05f, 0.05f);

            float lowOxygen = _currentIntensity[ScreenEffectType.LowOxygen];
            if (lowOxygen > 0f)
            {
                float oxyVignetteScale = dying > 0f
                    ? Mathf.Lerp(1f, 0.1f, Mathf.Clamp01(dying / 0.5f))
                    : 1f;
                float breathe = Breathe(4.4f);
                AddVignette(lowOxygen * (0.75f + 0.35f * breathe) * oxyVignetteScale, new Color(0.3f, 0.45f, 0.65f));
                saturation -= lowOxygen * (90f + 25f * breathe) * oxyVignetteScale;
            }

            // Critical blink: near-quiet between beats, hard red flash on the lub-dub (design §5 pulse).
            // Strong Dual Kawase (same path as machine UI) pulses with the beat — DoF alone is too soft.
            if (dying > 0f)
            {
                float blink = Mathf.Lerp(0.08f, 1f, dyingBeat);
                AddVignette(dying * blink * 0.95f, dyingVignetteColor);
                healthKawaseTarget = dying * Mathf.Lerp(0.15f, 0.8f, dyingBeat);
            }

            float bloodLoss = _currentIntensity[ScreenEffectType.BloodLossTunnelVision];
            if (bloodLoss > 0f)
            {
                float breathe = Breathe(5.2f);
                AddVignette(bloodLoss * (0.85f + 0.25f * breathe), new Color(0.35f, 0.06f, 0.06f));
                saturation -= bloodLoss * 75f;
            }

            float concussion = _currentIntensity[ScreenEffectType.Concussion];
            if (concussion > 0f)
            {
                blur += concussion * (0.5f + 0.4f * Flicker(1.1f, 4.3f));
                chromaticAberration += concussion * (0.65f + 0.55f * Flicker(0.9f, 8.6f));
            }

            float shock = _currentIntensity[ScreenEffectType.Shock];
            if (shock > 0f)
            {
                AddVignette(shock * (0.55f + 0.15f * Breathe(4.8f)), new Color(0.12f, 0.12f, 0.14f));
                saturation -= shock * 60f;
            }

            float shockBuildUp = _currentIntensity[ScreenEffectType.ShockBuildUp];
            if (shockBuildUp > 0f)
            {
                AddVignette(shockBuildUp * Mathf.Lerp(0.2f, 0.9f, Heartbeat(1.2f)), new Color(0.08f, 0.06f, 0.08f));
            }

            float drunk = _currentIntensity[ScreenEffectType.Drunk];
            SwayCamera(drunk);
            if (drunk > 0f)
            {
                // Swims in and out, and closes in fast near the end: the warning before passing out. Depth of field is too soft for it.
                healthKawaseTarget = Mathf.Max(healthKawaseTarget, drunk * drunk * Mathf.Lerp(0.45f, 0.8f, Breathe(4.6f)));
                chromaticAberration += drunk * drunk * 0.8f;
            }

            float enclosed = _currentIntensity[ScreenEffectType.Enclosed];
            if (enclosed > 0f)
            {
                AddVignette(enclosed * 0.75f, Color.black);
            }

            // Heavy gravity: the view bulges toward you and throbs with a racing heart, squeezes one way then the other
            // as if space itself were wobbling, sags under the weight, and greys out at the edges (6 g greys a pilot out).
            float heavy = _currentIntensity[ScreenEffectType.HeavyGravity];
            _gravitySettled = Mathf.MoveTowards(Mathf.Min(_gravitySettled, heavy), heavy, HeavyGravitySettleRate * deltaTime);
            float gravitySlam = Mathf.Clamp01((heavy - _gravitySettled) * 2f);
            float lens = 0f;
            float squeeze = 0f;
            if (heavy > 0f)
            {
                float beat = Heartbeat(0.85f);
                lens = heavy * (0.22f + 0.16f * beat + 0.06f * Breathe(2.9f)) + gravitySlam * 0.4f;
                squeeze = heavy * 0.3f * Mathf.Sin(time * 2.3f);
                AddVignette(heavy * (0.55f + 0.2f * beat) + gravitySlam * 0.45f, new Color(0.03f, 0.08f, 0.04f));
                chromaticAberration += heavy * (0.3f + 0.25f * beat) + gravitySlam * 0.6f;
                saturation -= heavy * 35f;
            }

            // Tripping: slow and smooth, against motion sickness. A dying body's red cue keeps its colour.
            float trip = _currentIntensity[ScreenEffectType.Trip];
            float hueShift = trip * (1f - dying) * 180f * Mathf.Sin(time * 2f * Mathf.PI / TripHueSeconds);
            lens += trip * (0.1f + (0.1f * Breathe(6.5f)));
            squeeze += trip * 0.15f * Mathf.Sin(time * 0.9f);
            chromaticAberration += trip * 0.35f;
            saturation += trip * 30f;
            ApplyLensDistortion(lens, squeeze, heavy);

            // Unconscious ends in a clean flat blackout (previous look) — do not pulse/tint it with dying.
            float unconscious = _currentIntensity[ScreenEffectType.Unconscious];
            if (unconscious > 0f)
            {
                saturation -= unconscious * 100f;
                contrast -= unconscious * 75f;
                blackoutAlpha = Mathf.Clamp01(unconscious * 1.6f - 0.3f);
            }

            // After the suppression gate: the map editor camera stays neutral, ghosts and observers get it.
            PollRoomLight(time);
            _roomSaturationCurrent = Mathf.MoveTowards(_roomSaturationCurrent, _roomSaturationTarget, RoomLightFadeSpeed * deltaTime);
            saturation += _roomSaturationCurrent;

            float hitFlash = ComputeHitFlash(deltaTime);
            if (hitFlash > 0f)
            {
                AddVignette(hitFlash, new Color(0.85f, 0.1f, 0.1f));
            }

            float blastFlash = ComputeBlastFlash(deltaTime);
            if (blastFlash > 0f)
            {
                AddVignette(blastFlash * 0.6f, new Color(1f, 0.94f, 0.82f));
            }

            float whiteout = ComputeWhiteout(deltaTime);
            if (whiteout > 0f)
            {
                AddVignette(whiteout * 1.5f, Color.white);
            }

            healthKawaseTarget = Mathf.Max(healthKawaseTarget, heatKawase);
            UpdateParticles(_emberParticles, Mathf.Max(fire, scorching * 0.7f), true);
            UpdateParticles(_frostParticles, freezing, false);

            _healthBackdropBlurCurrent = Mathf.MoveTowards(
                _healthBackdropBlurCurrent,
                healthKawaseTarget,
                8f * deltaTime);
            UiBackdropBlurContext.Intensity = Mathf.Max(_uiBackdropBlurCurrent, _healthBackdropBlurCurrent);

            Color finalVignetteColor = vignetteWeightSum > 0f ? vignetteColorSum / vignetteWeightSum : Color.black;
            float finalVignetteIntensity = Mathf.Clamp01(vignetteIntensity);

            _vignette.active = finalVignetteIntensity > 0.001f;
            _vignette.color.value = finalVignetteColor;
            _vignette.intensity.value = finalVignetteIntensity;
            _vignette.smoothness.value = 0.3f;

            _chromaticAberration.active = chromaticAberration > 0.001f;
            _chromaticAberration.intensity.value = Mathf.Clamp01(chromaticAberration);

            ApplyColorAdjustments(_colorAdjustments, saturation, contrast,
                Mathf.Max(glare, Mathf.Max(whiteout * WhiteoutPeakExposure, blastFlash * BlastFlashPeakExposure)), hueShift);

            ApplyDepthOfField(blur);

            UiBackdropBlurContext.BlackoutIntensity = blackoutAlpha;
        }

        /// <summary>
        /// <see cref="ScreenEffectType.HeavyGravity"/> follows the local living body every frame: on while it stands in a
        /// running generator's heavy field. A ghost feels no gravity.
        /// </summary>
        private void ProbeGravity()
        {
            if (_debugOverrideActive)
            {
                return;
            }

            _targetIntensity[ScreenEffectType.HeavyGravity] =
                _viewBody != null && StationGravity.InHeavyField(_viewBody.transform.position) ? 1f : 0f;
        }

        /// <param name="amount">Bulge, 0 for none.</param>
        /// <param name="squeeze">-1..1: squeezes the sides at positive, the top and bottom at negative.</param>
        /// <param name="sag">0..1: how far the middle of the bulge drops below the middle of the screen.</param>
        private void ApplyLensDistortion(float amount, float squeeze, float sag)
        {
            _lensDistortion.active = amount > 0.001f;
            if (!_lensDistortion.active)
            {
                return;
            }

            _lensDistortion.intensity.value = Mathf.Min(amount, MaxLensDistortion);
            _lensDistortion.xMultiplier.value = 1f - Mathf.Max(0f, squeeze);
            _lensDistortion.yMultiplier.value = 1f - Mathf.Max(0f, -squeeze);
            _lensDistortion.center.value = new Vector2(0.5f, 0.5f - (0.05f * sag));
            // Zoom in a little with the bulge, so the stretched edge stays off the screen.
            _lensDistortion.scale.value = 1f + (0.1f * amount);
        }

        private void ProbeHeat()
        {
            if (_heatProbe == null || _debugOverrideActive
                || !AtmosRenderContext.TryGetSnapshot(out AtmosRenderContext.Snapshot snapshot))
            {
                return;
            }

            Vector3 position = _heatProbe.position;
            // Walls and vacuum keep the last reading: a doorway step shouldn't drop the effect for a frame.
            if (AtmosCellVisualEncoding.TryReadTemperature(snapshot.TemperatureData, snapshot.MaskData,
                    snapshot.AtlasBounds, position.x, position.z, out float kelvin))
            {
                _targetIntensity[ScreenEffectType.Scorching] = ScorchingIntensity(kelvin);
            }
        }

        private float ComputeHitFlash(float deltaTime)
        {
            if (_hitFlashTimer < 0f)
            {
                return 0f;
            }

            _hitFlashTimer += deltaTime;
            const float total = HitFlashAttack + HitFlashDecay;

            if (_hitFlashTimer >= total)
            {
                _hitFlashTimer = -1f;
                return 0f;
            }

            if (_hitFlashTimer < HitFlashAttack)
            {
                return _hitFlashTimer / HitFlashAttack;
            }

            return 1f - (_hitFlashTimer - HitFlashAttack) / HitFlashDecay;
        }

        private float ComputeBlastFlash(float deltaTime)
        {
            if (_blastFlashTimer < 0f)
            {
                return 0f;
            }

            _blastFlashTimer += deltaTime;
            float total = BlastFlashAttack + _blastFlashDecay;

            if (_blastFlashTimer >= total)
            {
                _blastFlashTimer = -1f;
                return 0f;
            }

            float envelope;
            if (_blastFlashTimer < BlastFlashAttack)
            {
                envelope = _blastFlashTimer / BlastFlashAttack;
            }
            else
            {
                envelope = 1f - (_blastFlashTimer - BlastFlashAttack) / _blastFlashDecay;
            }

            return envelope * _blastFlashStrength;
        }

        /// <summary>Fast attack, a hold at full white for the first third, then an ease-out fade.</summary>
        private float ComputeWhiteout(float deltaTime)
        {
            if (_whiteoutTimer < 0f)
            {
                return 0f;
            }

            _whiteoutTimer += deltaTime;
            if (_whiteoutTimer >= _whiteoutSeconds)
            {
                _whiteoutTimer = -1f;
                return 0f;
            }

            if (_whiteoutTimer < WhiteoutAttack)
            {
                return _whiteoutTimer / WhiteoutAttack;
            }

            float hold = _whiteoutSeconds / 3f;
            if (_whiteoutTimer < hold)
            {
                return 1f;
            }

            float fade = (_whiteoutTimer - hold) / (_whiteoutSeconds - hold);
            return 1f - fade * fade;
        }

        /// <summary>
        /// Overrides only the parameters this frame drives, so the gameplay grade's own contrast and colour filter
        /// show through whenever no cue pulls on them.
        /// </summary>
        internal static void ApplyColorAdjustments(ColorAdjustments adjustments, float saturation, float contrast, float postExposure,
            float hueShift = 0f)
        {
            // Either way: shock and dark rooms drain colour, a fire's heat pushes it up.
            adjustments.saturation.overrideState = Mathf.Abs(saturation) > 0.001f;
            adjustments.contrast.overrideState = contrast < -0.001f;
            adjustments.postExposure.overrideState = postExposure > 0.001f;
            adjustments.hueShift.overrideState = Mathf.Abs(hueShift) > 0.001f;
            adjustments.active = adjustments.saturation.overrideState || adjustments.contrast.overrideState
                || adjustments.postExposure.overrideState || adjustments.hueShift.overrideState;
            adjustments.hueShift.value = Mathf.Clamp(hueShift, -180f, 180f);
            adjustments.postExposure.value = postExposure;
            adjustments.saturation.value = Mathf.Clamp(saturation, -100f, 100f);
            adjustments.contrast.value = Mathf.Clamp(contrast, -100f, 100f);
        }

        private void ApplyDepthOfField(float healthBlur)
        {
            // gaussianMaxRadius is hard-clamped to [0.5, 1.5] by URP.
            // Health blur keeps a few metres of in-focus range so it reads as soft vision, not a broken lens.
            // Diegetic UI focus uses Dual Kawase via UiBackdropBlurRendererFeature instead — DoF is too weak.
            bool blurActive = healthBlur > 0.001f;
            float blurT = Mathf.Clamp01(healthBlur);
            _depthOfField.active = blurActive;
            _depthOfField.mode.value = blurActive ? DepthOfFieldMode.Gaussian : DepthOfFieldMode.Off;

            if (!blurActive)
            {
                return;
            }

            _depthOfField.gaussianStart.value = Mathf.Lerp(50f, 3f, blurT);
            _depthOfField.gaussianEnd.value = Mathf.Lerp(60f, 6f, blurT);
            _depthOfField.gaussianMaxRadius.value = Mathf.Lerp(0.5f, 1.5f, blurT);
        }
    }
}
