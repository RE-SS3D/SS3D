using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Substances;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>
    /// Client: jets of gas out of a <see cref="GasCanister"/>'s open valve and out of every hole in its casing, sized by
    /// the synced flows and coloured by the gas it holds, plus one cloud when it bursts (gas-canisters.plan.md). The gas
    /// itself reaches the room through the atmos simulation and shows in the fog; this is the visible escape point.
    /// </summary>
    [RequireComponent(typeof(GasCanister))]
    public sealed class CanisterLeakVfx : MonoBehaviour
    {
        private const float JetRateAtFull = 90f;
        private const float BurstParticles = 70f;
        private const float JetAlpha = 0.5f;

        /// <summary>A gas the fog doesn't show still leaves a pale vapour at the hole.</summary>
        private static readonly Color ClearGasJet = new(0.92f, 0.95f, 1f, 0.45f);

        private static Material SharedMaterial;

        private readonly List<ParticleSystem> _holeJets = new();
        private GasCanister _canister;
        private ParticleSystem _valveJet;
        private byte _colorGas = GasCanister.NoGas;
        private Color _color = ClearGasJet;
        private bool _wasBurst;
        private bool _headless;

        private void Awake()
        {
            _canister = GetComponent<GasCanister>();
            _headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        }

        private void Start() => _wasBurst = _canister.IsBurst;

        private void LateUpdate()
        {
            if (_headless)
                return;

            if (_canister.Gas != _colorGas)
            {
                _colorGas = _canister.Gas;
                _color = GasColor(_colorGas);
            }

            Color color = _color;
            bool burst = _canister.IsBurst;
            if (burst && !_wasBurst)
                PlayBurstCloud(color);

            _wasBurst = burst;

            // A casing worn past /tg/'s 90% with no hole yet (a blast, a club) leaks at its seams: show it at the valve.
            float leak = burst ? 0f : _canister.LeakFlow;
            int holes = _canister.Holes.Count;
            float valve = burst ? 0f : Mathf.Max(_canister.ValveFlow, holes == 0 ? leak : 0f);
            Transform nozzle = _canister.ValveNozzle;
            _valveJet = Drive(_valveJet, valve, color, nozzle.position, nozzle.forward);

            while (_holeJets.Count < holes)
                _holeJets.Add(null);

            for (int i = 0; i < _holeJets.Count; i++)
            {
                if (i >= holes)
                {
                    _holeJets[i] = Drive(_holeJets[i], 0f, color, Vector3.zero, Vector3.up);
                    continue;
                }

                CanisterHole hole = _canister.Holes[i];
                // Holes share the leak; each still shows a strong enough jet to find.
                float level = holes > 0 ? Mathf.Max(leak / Mathf.Sqrt(holes), leak > 0f ? 0.15f : 0f) : 0f;
                _holeJets[i] = Drive(_holeJets[i], level, color, transform.TransformPoint(hole.LocalPoint),
                    transform.TransformDirection(hole.LocalNormal));
            }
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

        private ParticleSystem Drive(ParticleSystem jet, float level, Color color, Vector3 position, Vector3 direction)
        {
            if (level <= 0f)
            {
                if (jet != null && jet.isEmitting)
                    jet.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                return jet;
            }

            if (jet == null)
                jet = CreateJet();

            jet.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction.sqrMagnitude > 0.0001f ? direction : Vector3.up));
            ParticleSystem.MainModule main = jet.main;
            main.startColor = color;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f + (4.5f * level), 2f + (6f * level));
            ParticleSystem.EmissionModule emission = jet.emission;
            emission.rateOverTime = Mathf.Lerp(8f, JetRateAtFull, level);
            if (!jet.isEmitting)
                jet.Play(true);

            return jet;
        }

        private ParticleSystem CreateJet()
        {
            var go = new GameObject("GasJet");
            go.transform.SetParent(transform, false);
            ParticleSystem jet = go.AddComponent<ParticleSystem>();
            jet.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = jet.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 128;
            main.gravityModifier = -0.02f;
            main.playOnAwake = false;

            ParticleSystem.ShapeModule shape = jet.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9f;
            shape.radius = 0.01f;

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

        private void PlayBurstCloud(Color color)
        {
            var go = new GameObject("GasBurst");
            go.transform.SetPositionAndRotation(transform.position + (Vector3.up * 0.5f), Quaternion.identity);
            ParticleSystem cloud = go.AddComponent<ParticleSystem>();
            cloud.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = cloud.main;
            main.loop = false;
            main.duration = 0.3f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = color;
            main.maxParticles = (int)BurstParticles;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.playOnAwake = false;

            ParticleSystem.EmissionModule emission = cloud.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, BurstParticles) });

            ParticleSystem.ShapeModule shape = cloud.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.3f;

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
