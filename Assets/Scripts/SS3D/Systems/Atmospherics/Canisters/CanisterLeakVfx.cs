#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Substances;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>
    /// Client: jets of gas out of an <see cref="IGasLeakVfxSource"/>'s open valve and out of every hole in its casing,
    /// sized by the synced flows and coloured by the gas it holds, plus one cloud when it bursts (gas-canisters.plan.md).
    /// Shared by portable gas canisters, large tanks, and handheld gas tanks. Off while nothing leaks: a station holds dozens.
    /// </summary>
    public sealed class CanisterLeakVfx : MonoBehaviour
    {
        private const float JetRateAtFull = 90f;
        private const float BurstParticles = 70f;
        private const float JetAlpha = 0.5f;

        /// <summary>A gas the fog doesn't show still leaves a pale vapour at the hole.</summary>
        private static readonly Color ClearGasJet = new(0.92f, 0.95f, 1f, 0.45f);

        private static Material SharedMaterial;

        private readonly List<ParticleSystem> _holeJets = new();
        private IGasLeakVfxSource _source;
        private ParticleSystem _valveJet;
        private byte _colorGas = GasCanister.NoGas;
        private Color _color = ClearGasJet;
        private bool _wasBurst;

        private void Awake()
        {
            _source = GetComponent<IGasLeakVfxSource>();
            if (_source == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                enabled = false;
                return;
            }

            _source.OnLeakChanged += Wake;
        }

        private void OnDestroy()
        {
            if (_source != null)
                _source.OnLeakChanged -= Wake;
        }

        private void Start() => _wasBurst = _source.IsBurst;

        private void Wake() => enabled = true;

        private void LateUpdate()
        {
            bool burst = _source.IsBurst;
            float leak = burst ? 0f : _source.LeakFlow;
            float valveRaw = burst ? 0f : _source.ValveFlow;
            if (_source.Gas != _colorGas)
            {
                _colorGas = _source.Gas;
                _color = GasColor(_colorGas);
            }

            Color color = _color;
            float scale = Mathf.Clamp(_source.JetScale, 0.2f, 2f);
            if (burst && !_wasBurst)
                PlayBurstCloud(color, scale, _source.BurstOffset);

            _wasBurst = burst;

            // A casing worn past its leak threshold with no hole yet (a blast, a club) leaks at its seams: show it at the valve.
            int holes = _source.Holes.Count;
            float valve = burst ? 0f : Mathf.Max(valveRaw, holes == 0 ? leak : 0f);
            Transform nozzle = _source.ValveNozzle != null ? _source.ValveNozzle : transform;
            _valveJet = Drive(_valveJet, valve, color, nozzle.position, nozzle.forward, scale);

            while (_holeJets.Count < holes)
                _holeJets.Add(null);

            for (int i = 0; i < _holeJets.Count; i++)
            {
                if (i >= holes)
                {
                    _holeJets[i] = Drive(_holeJets[i], 0f, color, Vector3.zero, Vector3.up, scale);
                    continue;
                }

                CanisterHole hole = _source.Holes[i];
                // Holes share the leak; each still shows a strong enough jet to find.
                float level = holes > 0 ? Mathf.Max(leak / Mathf.Sqrt(holes), leak > 0f ? 0.15f : 0f) : 0f;
                _holeJets[i] = Drive(_holeJets[i], level, color, transform.TransformPoint(hole.LocalPoint),
                    transform.TransformDirection(hole.LocalNormal), scale);
            }

            // A holed vessel stays on: its jets move with it, and an extinguisher leaks again once refilled.
            enabled = !burst && (leak > 0f || valveRaw > 0f || holes > 0);
        }

        /// <summary>The jet colour for a gas id, from its reagent's gas form in the registry.</summary>
        public static Color GasColor(byte gas)
        {
            ReagentRegistry registry = SubSystems.TryGet(out AtmosSubSystem atmos) ? atmos.Reagents : null;
            return JetColor(GasVisualProfileBuilder.ResolveProfile(registry, gas));
        }

        /// <summary>
        /// A glowing gas (plasma) jets in its glow colour, a fogging gas (CO₂) in its fog colour, and a gas the fog
        /// doesn't show in a pale vapour, so the jet matches the cloud it feeds.
        /// </summary>
        public static Color JetColor(GasVisualProfile profile)
        {
            if (profile.EmissionIntensity > 0f && profile.EmissionColor.maxColorComponent > 0f)
                return WithAlpha(profile.EmissionColor, JetAlpha);
            if (profile.ScatterStrength > 0f && profile.ScatterColor.maxColorComponent > 0f)
                return WithAlpha(profile.ScatterColor, JetAlpha);

            return ClearGasJet;
        }

        private static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b, alpha);

        private ParticleSystem Drive(ParticleSystem jet, float level, Color color, Vector3 position, Vector3 direction, float scale)
        {
            if (level <= 0f)
            {
                if (jet != null && jet.isEmitting)
                    jet.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                return jet;
            }

            if (jet == null)
                jet = CreateJet(scale);

            jet.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction.sqrMagnitude > 0.0001f ? direction : Vector3.up));
            ParticleSystem.MainModule main = jet.main;
            main.startColor = color;
            float speedScale = Mathf.Lerp(0.55f, 1f, scale);
            main.startSpeed = new ParticleSystem.MinMaxCurve((1.2f + (4.5f * level)) * speedScale, (2f + (6f * level)) * speedScale);
            ParticleSystem.EmissionModule emission = jet.emission;
            emission.rateOverTime = Mathf.Lerp(8f, JetRateAtFull * Mathf.Lerp(0.5f, 1f, scale), level);
            if (!jet.isEmitting)
                jet.Play(true);

            return jet;
        }

        private ParticleSystem CreateJet(float scale)
        {
            var go = new GameObject("GasJet");
            go.transform.SetParent(transform, false);
            ParticleSystem jet = go.AddComponent<ParticleSystem>();
            jet.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = jet.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f * Mathf.Lerp(0.65f, 1f, scale), 0.7f * Mathf.Lerp(0.65f, 1f, scale));
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f * scale, 0.1f * scale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 128;
            main.gravityModifier = -0.02f;
            main.playOnAwake = false;

            ParticleSystem.ShapeModule shape = jet.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9f;
            shape.radius = 0.01f * scale;

            // Gas slows and spreads as it leaves the hole.
            ParticleSystem.LimitVelocityOverLifetimeModule drag = jet.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 3.5f;

            ParticleSystem.SizeOverLifetimeModule size = jet.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 6f));

            ParticleSystem.ColorOverLifetimeModule fade = jet.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.5f, 0.4f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            ConfigureRenderer(go.GetComponent<ParticleSystemRenderer>());
            return jet;
        }

        private void PlayBurstCloud(Color color, float scale, Vector3 offset)
        {
            var go = new GameObject("GasBurst");
            go.transform.SetPositionAndRotation(transform.position + transform.TransformVector(offset), Quaternion.identity);
            ParticleSystem cloud = go.AddComponent<ParticleSystem>();
            cloud.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = cloud.main;
            main.loop = false;
            main.duration = 0.3f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f * Mathf.Lerp(0.6f, 1f, scale), 6f * Mathf.Lerp(0.6f, 1f, scale));
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f * scale, 0.5f * scale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = color;
            int count = Mathf.Clamp(Mathf.RoundToInt(BurstParticles * Mathf.Lerp(0.5f, 1f, scale)), 20, (int)BurstParticles);
            main.maxParticles = count;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.playOnAwake = false;

            ParticleSystem.EmissionModule emission = cloud.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });

            ParticleSystem.ShapeModule shape = cloud.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.3f * scale;

            ParticleSystem.LimitVelocityOverLifetimeModule drag = cloud.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 2.5f;

            ParticleSystem.SizeOverLifetimeModule size = cloud.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 4f));

            ParticleSystem.ColorOverLifetimeModule fade = cloud.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            ConfigureRenderer(go.GetComponent<ParticleSystemRenderer>());
            cloud.Play(true);
        }

        private static void ConfigureRenderer(ParticleSystemRenderer renderer)
        {
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (SharedMaterial == null)
            {
                Shader dust = Resources.Load<Shader>("StructuralDamage/CollapseDust");
                if (dust != null)
                    SharedMaterial = new Material(dust) { name = "CanisterGas" };
            }

            renderer.sharedMaterial = SharedMaterial;
        }
    }
}
