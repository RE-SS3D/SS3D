#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Liquids;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Drops of blood thrown through the air: one shared particle emitter, each drop's fall traced through the world when
    /// it is thrown, so it dies where it lands and leaves a splat there (<see cref="BloodSplats"/>) at that moment. No
    /// particle collision runs. Purely a look, kept on each machine.
    /// </summary>
    [ProcessScoped("particle emitter reused across rounds; RoundMarks clears its drops")]
    public static class BloodDrops
    {
        // The trace's step and how long a drop may fall before it is given up on (thrown into space, say).
        private const float TraceStep = 0.06f;
        private const float LongestFall = 2.4f;
        private const int MostDrops = 4000;

        private static ParticleSystem Emitter;

        /// <summary>
        /// Throws a drop <paramref name="size"/> metres across from <paramref name="from"/> at <paramref name="velocity"/>;
        /// where it lands it leaves a splat a few times its size, longer the flatter it came in.
        /// </summary>
        public static void Throw(Vector3 from, Vector3 velocity, float size, float splatStrength = 1f)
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
                startColor = BleedingVfxCatalog.BloodColor,
                applyShapeToPosition = false,
            };

            if (Lands(from, velocity, out RaycastHit hit, out float seconds, out Vector3 impact))
            {
                drop.startLifetime = seconds;
                if (splatStrength > 0f)
                {
                    float down = Mathf.Max(Vector3.Dot(-impact, hit.normal), 0.5f);
                    float flat = Vector3.ProjectOnPlane(impact, hit.normal).magnitude;
                    float width = size * Random.Range(3.5f, 6f) * Mathf.Clamp(0.7f + down * 0.1f, 0.7f, 1.8f);
                    float stretch = 1f + Mathf.Clamp(flat / down, 0f, 3f) * 0.8f;
                    BloodSplats.AddLater(seconds, GibSurface.Seen(hit.point, hit.normal, hit.collider), hit.normal, impact, width,
                        stretch, splatStrength * Random.Range(0.8f, 1f));
                }
            }
            else
            {
                drop.startLifetime = LongestFall;
            }

            emitter.Emit(drop, 1);
        }

        // Traces a falling drop: where it meets something solid, when, and how fast it is going then.
        private static bool Lands(Vector3 from, Vector3 velocity, out RaycastHit landed, out float seconds, out Vector3 impact)
        {
            Vector3 gravity = Physics.gravity;
            Vector3 at = from;

            for (float t = 0f; t < LongestFall; t += TraceStep)
            {
                Vector3 next = at + velocity * TraceStep + gravity * (0.5f * TraceStep * TraceStep);
                Vector3 path = next - at;
                float length = path.magnitude;
                // Through loose items: a splat on one would hang in the air once it moved.
                if (length > 1e-5f && FloorLiquidGround.RaycastSolid(at, path / length, length, out landed))
                {
                    float share = landed.distance / length;
                    seconds = t + TraceStep * share;
                    impact = velocity + gravity * (TraceStep * share);
                    return true;
                }

                velocity += gravity * TraceStep;
                at = next;
            }

            landed = default;
            seconds = 0f;
            impact = velocity;
            return false;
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

            GameObject holder = new("Blood Drops");
            SessionScope.KeepAcrossScenes(holder, typeof(BloodDrops));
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
            BleedingVfxCatalog catalog = BleedingVfxCatalog.Instance;
            if (catalog != null && catalog.ParticleMaterial != null)
            {
                renderer.sharedMaterial = catalog.ParticleMaterial;
            }

            emitter.Play();
            Emitter = emitter;
            return emitter;
        }

        /// <summary>Takes every drop in the air away (a round's end).</summary>
        public static void Clear()
        {
            if (Emitter != null)
            {
                Emitter.Clear();
            }
        }
    }
}
