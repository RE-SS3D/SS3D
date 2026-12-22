using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Shared setup for fire particles. Flames (jet, tongue) are boxes in the world with a moving volume of fire inside
    /// (<c>Combat/FlameVolume</c>); smoke, haze and sparks are camera-facing (<c>Combat/Flame</c>). Flames and sparks
    /// are coloured together by <see cref="FlameRendererFeature"/>.
    /// </summary>
    public static class FlameParticleStyle
    {
        public enum Kind { Jet = 0, Tongue = 1, Smoke = 2, Ember = 3, Heat = 4 }

        /// <summary>Seconds a tongue lives, at least and at most.</summary>
        public const float MinTongueLife = 0.8f;
        public const float MaxTongueLife = 1.3f;

        private static readonly List<ParticleSystemVertexStream> Streams = new()
        {
            ParticleSystemVertexStream.Position,
            ParticleSystemVertexStream.Color,
            ParticleSystemVertexStream.UV,
            ParticleSystemVertexStream.StableRandomX,
            ParticleSystemVertexStream.AgePercent,
        };

        private static readonly List<ParticleSystemVertexStream> VolumeStreams = new()
        {
            ParticleSystemVertexStream.Position,
            ParticleSystemVertexStream.Color,
            ParticleSystemVertexStream.Center,
            ParticleSystemVertexStream.StableRandomX,
            ParticleSystemVertexStream.SizeXYZ,
            ParticleSystemVertexStream.AgePercent,
            ParticleSystemVertexStream.Velocity,
        };

        /// <param name="heat">How much one particle adds to the fire: 1 for a flame that shows its core alone.</param>
        /// <returns>Null when the shader is missing (stripped server build).</returns>
        public static Material CreateMaterial(Kind kind, float heat = 1f)
        {
            Shader shader = Resources.Load<Shader>(IsVolume(kind) ? "Combat/FlameVolume" : "Combat/Flame");
            if (shader == null) return null;
            Material material = new(shader) { name = $"Flame{kind}", hideFlags = HideFlags.HideAndDontSave };
            material.SetFloat("_Mode", (float)kind);
            material.SetFloat("_Heat", heat);
            if (!IsVolume(kind))
            {
                material.SetFloat("_SoftDistance", kind == Kind.Ember ? 0.06f : 0.4f);
                material.SetShaderPassEnabled(IsFire(kind) ? "UniversalForward" : "SS3DFlame", false);
            }

            // The opaque copy holds no transparents: haze must draw before the smoke, never over it.
            if (kind == Kind.Heat) material.renderQueue = (int)RenderQueue.Transparent - 10;
            return material;
        }

        /// <summary>A world-space, script-emitted system with turbulence; callers emit with explicit params.</summary>
        public static ParticleSystem Create(Transform parent, string name, Material material, int capacity,
            Kind kind, Gradient color, AnimationCurve size, float turbulence)
        {
            GameObject child = new(name);
            child.transform.SetParent(parent, false);
            ParticleSystem system = child.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = capacity;
            main.startSpeed = 0f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            ParticleSystem.ColorOverLifetimeModule colorModule = system.colorOverLifetime;
            colorModule.enabled = true;
            colorModule.color = color;
            ParticleSystem.SizeOverLifetimeModule sizeModule = system.sizeOverLifetime;
            sizeModule.enabled = true;
            sizeModule.size = new ParticleSystem.MinMaxCurve(1f, size);
            if (turbulence > 0f)
            {
                ParticleSystem.NoiseModule noise = system.noise;
                noise.enabled = true;
                noise.strength = turbulence;
                noise.frequency = 1.6f;
                noise.scrollSpeed = 0.8f;
                noise.damping = true;
                noise.quality = ParticleSystemNoiseQuality.Medium;
            }
            ParticleSystemRenderer renderer = child.GetComponent<ParticleSystemRenderer>();
            Paint(renderer, material, kind);
            system.Play();
            return system;
        }

        /// <summary>Points a system's renderer at a flame material with the streams the shader reads.</summary>
        public static void Paint(ParticleSystemRenderer renderer, Material material, Kind kind)
        {
            renderer.sharedMaterial = material;
            if (IsVolume(kind))
            {
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                renderer.enableGPUInstancing = false;
                renderer.alignment = ParticleSystemRenderSpace.World;
                renderer.SetActiveVertexStreams(VolumeStreams);
            }
            else
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.alignment = ParticleSystemRenderSpace.View;
                renderer.SetActiveVertexStreams(Streams);
            }

            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortMode = ParticleSystemSortMode.None;
            if (IsFire(kind) && !renderer.TryGetComponent<FlameSource>(out _)) renderer.gameObject.AddComponent<FlameSource>();
        }

        /// <summary>The flames of a burning surface; emit with <see cref="EmitTongue"/>.</summary>
        public static ParticleSystem CreateTongues(Transform parent, string name, Material material, int capacity) =>
            Create(parent, name, material, capacity, Kind.Tongue, Fade(Color.white, Color.white, 1f, 0.3f, 0.6f),
                AnimationCurve.Constant(0f, 1f, 1f), 0f);

        /// <summary>The sparks that fly off a fire; emit with <see cref="EmitEmber"/>.</summary>
        public static ParticleSystem CreateEmbers(Transform parent, string name, Material material, int capacity) =>
            Create(parent, name, material, capacity, Kind.Ember, Fade(Color.white, Color.white, 1f, 0.05f, 0.8f),
                AnimationCurve.Linear(0f, 1f, 1f, 0.5f), 1.2f);

        /// <summary>A flame standing at <paramref name="foot"/>. Flames that overlap join into one fire.</summary>
        /// <param name="height">Metres to its tallest tips; most of it burns below half of that.</param>
        /// <param name="width">Metres across its foot, sway included.</param>
        /// <param name="drift">Metres a second it moves; it leans the same way.</param>
        public static void EmitTongue(ParticleSystem tongues, Vector3 foot, float height, float width, Vector3 drift)
        {
            float metres = height * Random.Range(0.75f, 1.25f);
            tongues.Emit(new ParticleSystem.EmitParams
            {
                position = foot + Vector3.up * (metres * 0.5f),
                velocity = drift,
                startLifetime = Random.Range(MinTongueLife, MaxTongueLife),
                startSize3D = new Vector3(width, metres, width),
                startColor = Color.white,
            }, 1);
        }

        public static void EmitEmber(ParticleSystem embers, Vector3 from, Vector3 drift) =>
            embers.Emit(new ParticleSystem.EmitParams
            {
                position = from,
                velocity = Vector3.up * Random.Range(1f, 2f) + Random.insideUnitSphere * 0.6f + drift,
                startLifetime = Random.Range(0.8f, 1.5f),
                startSize = Random.Range(0.035f, 0.08f),
                rotation = Random.Range(0f, 360f),
                startColor = Color.white,
            }, 1);

        /// <summary>Rises to <paramref name="peakAlpha"/> at <paramref name="peakAt"/>, holds to <paramref name="holdTo"/>, then falls to nothing. A peak at 0 starts full.</summary>
        public static Gradient Fade(Color start, Color end, float peakAlpha, float peakAt = 0.12f, float holdTo = 0f)
        {
            Gradient gradient = new();
            GradientAlphaKey[] alpha = peakAt <= 0f
                ? new[] { new GradientAlphaKey(peakAlpha, 0f), new GradientAlphaKey(peakAlpha, holdTo), new GradientAlphaKey(0f, 1f) }
                : holdTo > peakAt
                ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peakAlpha, peakAt), new GradientAlphaKey(peakAlpha, holdTo), new GradientAlphaKey(0f, 1f) }
                : new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peakAlpha, peakAt), new GradientAlphaKey(0f, 1f) };
            gradient.SetKeys(new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) }, alpha);
            return gradient;
        }

        private static bool IsVolume(Kind kind) => kind is Kind.Jet or Kind.Tongue;

        private static bool IsFire(Kind kind) => kind is Kind.Jet or Kind.Tongue or Kind.Ember;
    }
}
