#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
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
    /// <see cref="Land"/> says the liquid comes down.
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

        // Metres across a drop, smallest and largest.
        private static readonly Vector2 DropSize = new(0.03f, 0.075f);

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

        /// <summary>Client: one drop, flying <paramref name="seconds"/> or, given none, until it lands.</summary>
        public static void Throw(Vector3 from, Vector3 velocity, float size, Color colour, float seconds = 0f)
        {
            ParticleSystem emitter = EnsureEmitter();
            if (emitter == null)
            {
                return;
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
        public static bool Land(Vector3 from, Vector3 velocity, out Vector3 point, out float seconds)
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
                    seconds = t + TraceStep * hit.distance / length;
                    return true;
                }

                velocity += gravity * TraceStep;
                at = next;
            }

            point = at;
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

            ParticleSystemRenderer renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog != null && catalog.DropMaterial != null)
            {
                renderer.sharedMaterial = catalog.DropMaterial;
            }

            emitter.Play();
            Emitter = emitter;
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
