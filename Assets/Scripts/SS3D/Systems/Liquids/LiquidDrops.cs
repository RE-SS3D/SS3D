#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Gravity;
using SS3D.Systems.Substances;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Liquid thrown through the air, so a spill is seen to happen: a bucket knocked over, someone throwing up, a stream.
    /// Drops in the liquid's colour fly from where it left and die where they land, a moment before the pool shows there
    /// (cleaning.md §2). One shared particle emitter on each client, as the gib's blood drops are; the pool itself is the
    /// server's (<see cref="FloorLiquidSubSystem.ServerPour(Vector3, IReadOnlyList{MixtureEntry}, float)"/>), poured where
    /// <see cref="Land"/> says the liquid comes down. Without gravity they glide to where that pool hovers
    /// (<see cref="FloorLiquidFloat"/>), hang there a moment as beads like those round it, and are gone.
    /// </summary>
    public static class LiquidDrops
    {
        // The trace's step, and how long a drop may fall before it is given up on (thrown into space, say).
        private const float TraceStep = 0.05f;
        private const float LongestFall = 2.4f;
        private const int MostDrops = 3000;

        // Drops to a litre, and the fewest and most for one splash.
        private const float DropsPerLitre = 90f;
        private const int FewestDrops = 12;
        private const int MostInASplash = 160;

        // Without gravity: the speed the air takes off a drop each second (m/s²; a particle's drag is that, not a share of its
        // speed), how far a drop that would land nowhere drifts (seconds of its throw), how strongly those hanging wander, and
        // how far (m) off a wall they stop.
        private const float HangDrag = 5f;
        private const float DriftSeconds = 0.8f;
        private const float HangWander = 0.12f;
        private const float OffTheWall = 0.06f;

        // The share of its life after which a drop shrinks away. Falling, that is its last frames before it lands.
        private const float ShrinksFrom = 0.88f;

        // Seconds a drop hangs, and metres it stops under and over the height the pools hover at.
        private static readonly Vector2 HangSeconds = new(1f, 2.4f);
        private static readonly Vector2 HangHeight = new(-0.25f, 0.45f);

        // Metres across a drop, smallest and largest.
        private static readonly Vector2 DropSize = new(0.03f, 0.075f);

        private static readonly int ParticlesId = Shader.PropertyToID("_Particles");

        private static ParticleSystem Emitter;

        /// <summary>
        /// Client: <paramref name="litres"/> thrown out at <paramref name="from"/>, at <paramref name="velocity"/>, fanned out by
        /// <paramref name="spread"/> metres a second each way. Each drop flies <paramref name="seconds"/>, or, given none, until
        /// it meets something solid: a drop aimed into a container would fall through it, as a loose item, to the floor.
        /// </summary>
        public static void Splash(Vector3 from, Vector3 velocity, float spread, Color colour, float litres, float seconds = 0f)
        {
            int drops = Mathf.Clamp(Mathf.RoundToInt(litres * DropsPerLitre), FewestDrops, MostInASplash);
            for (int i = 0; i < drops; i++)
            {
                Throw(from + Random.insideUnitSphere * 0.03f, velocity + Random.insideUnitSphere * spread,
                    Random.Range(DropSize.x, DropSize.y), colour, seconds);
            }
        }

        /// <summary>
        /// Client: one drop, flying <paramref name="seconds"/> or, given none, until it lands. Without gravity it comes to where
        /// it would have, over the floor there, slowing as it goes.
        /// </summary>
        public static void Throw(Vector3 from, Vector3 velocity, float size, Color colour, float seconds = 0f)
        {
            ParticleSystem emitter = EnsureEmitter();
            if (emitter == null)
            {
                return;
            }

            bool weightless = !StationGravity.IsOn;
            Weigh(weightless);
            Dress(weightless);
            if (weightless)
            {
                velocity = Glide(from, velocity, ref seconds);
            }

            ParticleSystem.EmitParams drop = new()
            {
                position = from,
                velocity = velocity,
                startSize = size,
                startColor = colour,
                startLifetime = seconds > 0f ? seconds : Land(from, velocity, out _, out float landing) ? landing : LongestFall,
                applyShapeToPosition = false,
            };
            emitter.Emit(drop, 1);
        }

        /// <summary>
        /// Where liquid leaving <paramref name="from"/> at <paramref name="velocity"/> comes down, and after how long. False if
        /// it meets nothing solid before it is given up on. Passes through loose items, as a pool doesn't lie on them.
        /// </summary>
        public static bool Land(Vector3 from, Vector3 velocity, out Vector3 point, out float seconds) =>
            Land(from, velocity, out point, out seconds, out _);

        /// <summary>As <see cref="Land(Vector3, Vector3, out Vector3, out float)"/>, with the way what it met faces.</summary>
        public static bool Land(Vector3 from, Vector3 velocity, out Vector3 point, out float seconds, out Vector3 normal)
        {
            Vector3 gravity = Physics.gravity;
            Vector3 at = from;
            for (float t = 0f; t < LongestFall; t += TraceStep)
            {
                Vector3 next = at + velocity * TraceStep + gravity * (0.5f * TraceStep * TraceStep);
                Vector3 path = next - at;
                float length = path.magnitude;
                if (length > 1e-5f && FloorLiquidGround.RaycastSolid(at, path / length, length, out RaycastHit hit))
                {
                    point = hit.point;
                    normal = hit.normal;
                    seconds = t + TraceStep * hit.distance / length;
                    return true;
                }

                velocity += gravity * TraceStep;
                at = next;
            }

            point = at;
            normal = Vector3.up;
            seconds = LongestFall;
            return false;
        }

        /// <summary>
        /// The colour its drops are: between how it looks deep and thin, lightened a little, as the drops aren't lit and a
        /// drop flying through a dim room is seen by the light it catches.
        /// </summary>
        public static Color ColourOf(FloorLiquidKinds kinds, IReadOnlyList<MixtureEntry> contents)
        {
            if (kinds == null)
            {
                return Color.grey;
            }

            FloorLiquidLook look = FloorLiquidLook.Of(kinds, kinds.MixOf(contents), 0f);
            float4 mid = math.lerp(look.Deep, look.Thin, 0.5f);
            Color colour = Color.Lerp(new Color(mid.x, mid.y, mid.z), Color.white, 0.15f) * 1.25f;
            colour.a = Mathf.Clamp(math.max(look.Deep.w, look.Thin.w), 0.75f, 1f);
            return colour;
        }

        /// <summary>
        /// Client: the drops in the air fall, or without gravity slow down and hang where they are. Called each frame, as gravity
        /// can go or come back while they fly.
        /// </summary>
        internal static void Weigh(bool weightless)
        {
            if (Emitter == null)
            {
                return;
            }

            ParticleSystem.MainModule main = Emitter.main;
            float gravity = weightless ? 0f : 1f;
            if (Mathf.Approximately(main.gravityModifierMultiplier, gravity))
            {
                return;
            }

            main.gravityModifierMultiplier = gravity;
            ParticleSystem.LimitVelocityOverLifetimeModule air = Emitter.limitVelocityOverLifetime;
            air.enabled = weightless;
            ParticleSystem.NoiseModule wander = Emitter.noise;
            wander.enabled = weightless;
            if (weightless)
            {
                Dress(true);
            }
        }

        /// <summary>Takes every drop in the air away (a round's end).</summary>
        /// <summary>Removes every drop in flight and returns how many there were.</summary>
        public static int Clear()
        {
            if (Emitter == null)
            {
                return 0;
            }

            int count = Emitter.particleCount;
            Emitter.Clear();
            return count;
        }

        // Beads while they hang, and as those fall when gravity comes back; plain drops from the next one thrown under it.
        private static void Dress(bool beads)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            Material material = catalog == null ? null : beads && catalog.DropletMaterial != null ? catalog.DropletMaterial : catalog.DropMaterial;
            ParticleSystemRenderer renderer = Emitter.GetComponent<ParticleSystemRenderer>();
            if (material != null && renderer.sharedMaterial != material)
            {
                renderer.sharedMaterial = material;
            }
        }

        // The speed that brings a weightless drop to rest where it goes: to the end of its arc when that is given, as into a
        // container, or else to over the floor where it would land, stopping short of anything solid on the way. The pool is
        // poured there with gravity or without, so the drops and the pool meet.
        private static Vector3 Glide(Vector3 from, Vector3 velocity, ref float seconds)
        {
            Vector3 to;
            if (seconds > 0f)
            {
                to = from + velocity * seconds + Physics.gravity * (0.5f * seconds * seconds);
            }
            else
            {
                if (!Land(from, velocity, out to, out _))
                {
                    to = from + velocity * DriftSeconds;
                }
                else if (FloorLiquidGround.TryFloorUnder(to, out float floor))
                {
                    to.y = floor + FloorLiquidFloat.Height + Random.Range(HangHeight.x, HangHeight.y);
                }

                Vector3 path = to - from;
                float length = path.magnitude;
                if (length > 1e-3f && FloorLiquidGround.RaycastSolid(from, path / length, length, out RaycastHit hit))
                {
                    to = hit.point + hit.normal * OffTheWall;
                }

                seconds = Random.Range(HangSeconds.x, HangSeconds.y);
            }

            // Fast enough to stop just there; or, where it hasn't the time to, to be there still moving when its time is up.
            float distance = (to - from).magnitude;
            float speed = Mathf.Sqrt(2f * HangDrag * distance);
            if (speed > HangDrag * seconds)
            {
                speed = distance / seconds + 0.5f * HangDrag * seconds;
            }

            return (to - from).normalized * speed;
        }

        private static ParticleSystem EnsureEmitter()
        {
            if (Emitter != null)
            {
                return Emitter;
            }

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !UnityEngine.Application.isPlaying)
            {
                return null;
            }

            GameObject holder = new("Liquid Drops");
            SessionScope.KeepAcrossScenes(holder, typeof(LiquidDrops));
            ParticleSystem emitter = holder.AddComponent<ParticleSystem>();
            emitter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = emitter.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1f;
            main.startSpeed = 0f;
            main.maxParticles = MostDrops;

            ParticleSystem.EmissionModule emission = emitter.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = emitter.shape;
            shape.enabled = false;
            ParticleSystem.SizeOverLifetimeModule size = emitter.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1f, 0f, 0f), new Keyframe(ShrinksFrom, 1f, 0f, 0f), new Keyframe(1f, 0f, 0f, 0f)));

            // Both only without gravity (Weigh): the air stops the drops, and they wander a little where they hang.
            ParticleSystem.LimitVelocityOverLifetimeModule air = emitter.limitVelocityOverLifetime;
            air.enabled = false;
            air.limit = float.MaxValue;
            air.dampen = 0f;
            air.drag = HangDrag;
            air.multiplyDragByParticleSize = false;
            air.multiplyDragByParticleVelocity = false;
            ParticleSystem.NoiseModule wander = emitter.noise;
            wander.enabled = false;
            wander.strength = HangWander;
            wander.frequency = 0.7f;
            wander.scrollSpeed = 0.3f;

            ParticleSystemRenderer renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            // What StationLiquidDroplets.shader draws a particle from, in its order; the plain drops' material reads the first three.
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.Center,
                ParticleSystemVertexStream.SizeX,
                ParticleSystemVertexStream.StableRandomX,
            });
            MaterialPropertyBlock particles = new();
            particles.SetFloat(ParticlesId, 1f);
            renderer.SetPropertyBlock(particles);

            emitter.Play();
            Emitter = emitter;
            Dress(false);
            return emitter;
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Emitter = null;
            return 0;
        }
    }
}
