#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Firefighting
{
    /// <summary>
    /// Client: one spray out of an extinguisher. A hard jet of drops leaves the nozzle, mist billows along the wedge it
    /// covers and hangs a moment, and drops fall out of it onto the floor. Looks only; the server does the cooling.
    /// </summary>
    public static class ExtinguisherSprayVfx
    {
        public const float SpraySeconds = 0.5f;

        /// <summary>How long after a spray everything is gone.</summary>
        private const float WholeSeconds = 3.2f;

        /// <summary>Half of how wide the wedge opens, degrees (<see cref="ExtinguisherSpray"/>'s three tiles at three).</summary>
        private const float HalfAngle = 20f;

        private static readonly List<ParticleSystemVertexStream> Streams = new()
        {
            ParticleSystemVertexStream.Position,
            ParticleSystemVertexStream.Color,
            ParticleSystemVertexStream.UV,
            ParticleSystemVertexStream.StableRandomX,
            ParticleSystemVertexStream.AgePercent,
        };

        private static Material MistMaterial;
        private static Material DropMaterial;

        /// <summary>How many sprays this peer has shown, for tests.</summary>
        public static int Shown { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            MistMaterial = null;
            DropMaterial = null;
            Shown = 0;
        }

        /// <summary>Plays one spray. Returns it, so the caller can keep it at the nozzle; null when nothing is drawn.</summary>
        public static GameObject Play(Vector3 position, Vector3 direction)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || direction.sqrMagnitude < 0.0001f)
                return null;

            GameObject spray = Build(position, direction);
            if (spray == null)
                return null;

            foreach (ParticleSystem particles in spray.GetComponentsInChildren<ParticleSystem>())
                particles.Play(false);

            Shown++;
            return spray;
        }

        /// <summary>The whole effect, not yet playing. Null when its shader is missing.</summary>
        public static GameObject Build(Vector3 position, Vector3 direction)
        {
            if (!EnsureMaterials())
                return null;

            var root = new GameObject("ExtinguisherSpray");
            root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            // Outlives its children, and takes them with it.
            ParticleSystem clock = root.AddComponent<ParticleSystem>();
            clock.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = clock.main;
            main.loop = false;
            main.duration = WholeSeconds;
            main.playOnAwake = false;
            main.stopAction = ParticleSystemStopAction.Destroy;
            ParticleSystem.EmissionModule none = clock.emission;
            none.enabled = false;
            root.GetComponent<ParticleSystemRenderer>().enabled = false;

            BuildMist(root.transform);
            BuildJet(root.transform);
            BuildDrops(root.transform);
            return root;
        }

        private static void BuildMist(Transform root)
        {
            ParticleSystem mist = Create(root, "Mist", MistMaterial, 240f, 160, HalfAngle);
            ParticleSystem.MainModule main = mist.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            // With the drag, each puff stops somewhere between the nozzle and the end of the wedge (speed² / 2 drag).
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.8f, 9.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.2f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(1f, 1f, 1f, 0.5f);
            main.gravityModifier = -0.015f;
            Slow(mist, 16f);
            Grow(mist, new AnimationCurve(new Keyframe(0f, 0.1f, 0f, 13f), new Keyframe(0.13f, 0.8f), new Keyframe(1f, 1.3f)));
            // Thick out of the horn, thin by the end of the wedge, and hanging there a while.
            Fade(mist, 0.01f, 0.2f, 0.5f);

            ParticleSystem.NoiseModule noise = mist.noise;
            noise.enabled = true;
            noise.strength = 0.2f;
            noise.frequency = 0.8f;
            noise.damping = true;
            Collide(mist, 0f);
        }

        private static void BuildJet(Transform root)
        {
            ParticleSystem jet = Create(root, "Jet", DropMaterial, 150f, 110, HalfAngle * 0.4f);
            ParticleSystem.MainModule main = jet.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.09f, 0.17f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(10f, 14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.026f);
            main.startColor = new Color(0.93f, 0.98f, 1f, 0.6f);
            main.gravityModifier = 0.3f;
            Fade(jet, 0.02f, 0.5f);
            Stretch(jet, 9f);
            Collide(jet, 0.8f);
        }

        private static void BuildDrops(Transform root)
        {
            ParticleSystem drops = Create(root, "Drops", DropMaterial, 130f, 96, HalfAngle);
            ParticleSystem.MainModule main = drops.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.016f, 0.034f);
            main.startColor = new Color(0.85f, 0.94f, 1f, 0.75f);
            main.gravityModifier = 1f;
            Fade(drops, 0.05f, 0.8f);
            Stretch(drops, 6f);
            Collide(drops, 0.45f);
        }

        private static ParticleSystem Create(Transform root, string name, Material material, float rate, int capacity, float angle)
        {
            var child = new GameObject(name);
            child.transform.SetParent(root, false);
            ParticleSystem particles = child.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = particles.main;
            main.loop = false;
            main.duration = SpraySeconds;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = capacity;
            ParticleSystem.EmissionModule emission = particles.emission;
            // A burst at the squeeze, tailing off as the lever comes up.
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(rate, new AnimationCurve(
                new Keyframe(0f, 1.6f), new Keyframe(0.25f, 1.1f), new Keyframe(0.8f, 0.9f), new Keyframe(1f, 0.1f)));
            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = 0.02f;
            ParticleSystemRenderer renderer = child.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.SetActiveVertexStreams(Streams);
            renderer.maxParticleSize = 1f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return particles;
        }

        private static void Slow(ParticleSystem particles, float drag)
        {
            ParticleSystem.LimitVelocityOverLifetimeModule limit = particles.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 100f;
            limit.drag = drag;
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;
        }

        private static void Grow(ParticleSystem particles, AnimationCurve curve)
        {
            ParticleSystem.SizeOverLifetimeModule size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, curve);
        }

        private static void Fade(ParticleSystem particles, float inBy, float outFrom, float left = 0.85f)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, inBy), new GradientAlphaKey(left, outFrom),
                    new GradientAlphaKey(0f, 1f),
                });
            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
        }

        /// <summary>
        /// Drawn <paramref name="length"/> times as long as wide. The length trails behind, so a drop starts as nothing and
        /// grows as it flies, never reaching back past the nozzle.
        /// </summary>
        private static void Stretch(ParticleSystem particles, float length)
        {
            Grow(particles, new AnimationCurve(new Keyframe(0f, 0f, 0f, 4f), new Keyframe(0.3f, 1f), new Keyframe(1f, 1f)));
            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0f;
            renderer.lengthScale = length;
        }

        private static void Collide(ParticleSystem particles, float lifetimeLoss)
        {
            ParticleSystem.CollisionModule collision = particles.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.collidesWith = LayerMask.GetMask("Default", "Walls");
            collision.enableDynamicColliders = false;
            collision.dampen = 0.6f;
            collision.bounce = 0.15f;
            collision.radiusScale = 0.1f;
            collision.lifetimeLoss = lifetimeLoss;
            collision.quality = ParticleSystemCollisionQuality.Medium;
        }

        private static bool EnsureMaterials()
        {
            if (MistMaterial != null && DropMaterial != null)
                return true;

            Shader shader = Resources.Load<Shader>("Firefighting/ExtinguisherSpray");
            if (shader == null)
                return false;

            MistMaterial = new Material(shader) { name = "ExtinguisherMist", hideFlags = HideFlags.HideAndDontSave };
            DropMaterial = new Material(shader) { name = "ExtinguisherDrop", hideFlags = HideFlags.HideAndDontSave };
            DropMaterial.SetFloat("_Mode", 1f);
            return true;
        }
    }
}
