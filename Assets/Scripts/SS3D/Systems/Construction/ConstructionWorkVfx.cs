#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Rendering.URP;
using SS3D.Systems.Assembly;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Client-side visual feedback for construction and assembly steps: soft rising smoke/dust clouds
    /// (using <c>StructuralDamage/CollapseDust</c>), spinning material sprite particles from the
    /// <see cref="DebrisSpriteVfx"/> atlas (steel sheet scraps, nuts/bolts/gears for machinery, glass shards, wood
    /// chips, electronics parts and wire clippings), and hiding consumable items in hand via
    /// <see cref="RendererHiding.Reason.InUse"/>.
    /// </summary>
    public static class ConstructionWorkVfx
    {
        private static Material SharedSmokeMaterial;

        /// <summary>
        /// Hides <paramref name="item"/>'s world renderers (skipping interaction outline shells) under
        /// <see cref="RendererHiding.Reason.InUse"/>, recording them in <paramref name="tracked"/> so
        /// <see cref="UnhideRenderers"/> always restores the exact same renderers.
        /// </summary>
        public static void HideHeldItem(Item item, List<Renderer> tracked)
        {
            if (tracked == null)
            {
                return;
            }

            UnhideRenderers(tracked);
            if (item == null)
            {
                return;
            }

            Renderer[] renderers = item.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || InteractionOutlineView.IsOutlineRenderer(renderer))
                {
                    continue;
                }

                RendererHiding.Set(renderer, RendererHiding.Reason.InUse, true);
                tracked.Add(renderer);
            }
        }

        /// <summary>Restores every renderer previously hidden by <see cref="HideHeldItem"/>.</summary>
        public static void UnhideRenderers(List<Renderer> tracked)
        {
            if (tracked == null || tracked.Count == 0)
            {
                return;
            }

            for (int i = 0; i < tracked.Count; i++)
            {
                Renderer renderer = tracked[i];
                if (renderer != null)
                {
                    RendererHiding.Set(renderer, RendererHiding.Reason.InUse, false);
                }
            }

            tracked.Clear();
        }

        /// <summary>Lively periodic smoke puff + spinning material sprites while a timed build step is in progress.</summary>
        public static ParticleSystem EmitWorkPulse(Vector3 point, Vector3 normal, AssemblyWorkVfxKind kind)
        {
            if (kind == AssemblyWorkVfxKind.None)
            {
                return null;
            }

            Vector3 origin = LiftOrigin(point, normal);
            Vector3 launch = LaunchDirection(normal, upwardBias: 0.85f);
            ParticleSystem smoke = EmitSmoke(origin, SmokeColor(kind, 0.42f), count: 8, minSize: 0.26f, maxSize: 0.50f,
                minSpeed: 0.25f, maxSpeed: 0.70f, minLife: 0.60f, maxLife: 1.05f, radius: 0.19f, angle: 76f, rise: 0.24f);
            EmitDebris(origin, launch, kind, complete: false);
            return smoke;
        }

        /// <summary>Full cartoon completion smoke cloud + spinning sprite burst when a build/assemble step finishes.</summary>
        public static ParticleSystem EmitCompleteBurst(Vector3 point, Vector3 normal, AssemblyWorkVfxKind kind)
        {
            if (kind == AssemblyWorkVfxKind.None)
            {
                return null;
            }

            Vector3 origin = LiftOrigin(point, normal);
            Vector3 launch = LaunchDirection(normal, upwardBias: 1.05f);
            ParticleSystem smoke = EmitSmoke(origin, SmokeColor(kind, 0.50f), count: 16, minSize: 0.34f, maxSize: 0.68f,
                minSpeed: 0.38f, maxSpeed: 1.10f, minLife: 0.72f, maxLife: 1.30f, radius: 0.27f, angle: 82f, rise: 0.21f);
            EmitDebris(origin, launch, kind, complete: true);
            return smoke;
        }

        private static void EmitDebris(Vector3 origin, Vector3 direction, AssemblyWorkVfxKind kind, bool complete)
        {
            float speed = complete ? 2.8f : 2.25f;
            float spread = complete ? 78f : 68f;
            float life = complete ? 2.3f : 1.85f;

            switch (kind)
            {
                case AssemblyWorkVfxKind.Metal:
                    DebrisSpriteVfx.BurstSteel(origin, direction, mechanism: false, complete ? 7 : 3, speed,
                        complete ? 0.095f : 0.075f, spread, life);
                    break;
                case AssemblyWorkVfxKind.Machinery:
                    DebrisSpriteVfx.BurstSteel(origin, direction, mechanism: true, complete ? 9 : 4, speed,
                        complete ? 0.115f : 0.095f, spread, life, small: !complete);
                    break;
                case AssemblyWorkVfxKind.Glass:
                    DebrisSpriteVfx.Burst(origin, direction, DebrisKind.Glass, complete ? 9 : 4, speed * 0.96f,
                        complete ? 0.108f : 0.09f, spread, life);
                    break;
                case AssemblyWorkVfxKind.Wood:
                    DebrisSpriteVfx.Burst(origin, direction, DebrisKind.Wood, complete ? 8 : 4, speed * 0.95f,
                        complete ? 0.115f : 0.10f, spread, life);
                    break;
                case AssemblyWorkVfxKind.Electronics:
                    DebrisSpriteVfx.Burst(origin, direction, DebrisKind.Electronics, complete ? 8 : 3, speed * 0.96f,
                        complete ? 0.112f : 0.095f, spread, life);
                    DebrisSpriteVfx.BurstSteel(origin, direction, mechanism: true, complete ? 3 : 1, speed * 0.9f,
                        complete ? 0.10f : 0.085f, spread, life, small: true);
                    break;
                case AssemblyWorkVfxKind.Wiring:
                    DebrisSpriteVfx.Burst(origin, direction, DebrisKind.Electronics, complete ? 7 : 3, speed * 0.92f,
                        complete ? 0.108f : 0.095f, spread, life, DebrisSpriteVfx.ElectronicsWireStart);
                    break;
            }
        }

        private static ParticleSystem EmitSmoke(Vector3 origin, Color color, int count, float minSize, float maxSize,
            float minSpeed, float maxSpeed, float minLife, float maxLife, float radius, float angle, float rise)
        {
            if (!EnsureSmokeMaterial())
            {
                return null;
            }

            GameObject emitter = new("Assembly work smoke");
            emitter.SetActive(false);
            emitter.transform.SetPositionAndRotation(origin, Quaternion.Euler(-90f, 0f, 0f));

            ParticleSystem particles = emitter.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(minLife, maxLife);
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count + 4;
            main.stopAction = ParticleSystemStopAction.Destroy;

            var emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = radius;

            var velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.y = new ParticleSystem.MinMaxCurve(rise);

            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.55f, 1f, 1.85f));

            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            Gradient gradient = new();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.1f),
                    new GradientAlphaKey(0.55f, 0.45f),
                    new GradientAlphaKey(0f, 1f),
                });
            fade.color = gradient;

            var renderer = emitter.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = SharedSmokeMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            emitter.SetActive(true);
            particles.Play();
            return particles;
        }

        private static Vector3 LiftOrigin(Vector3 point, Vector3 normal)
        {
            Vector3 offset = normal.sqrMagnitude > 0.0001f ? normal.normalized * 0.06f : Vector3.zero;
            Vector3 origin = point + offset;
            if (origin.y >= -0.05f && origin.y < 0.35f)
            {
                origin.y = 0.35f;
            }

            return origin;
        }

        private static Vector3 LaunchDirection(Vector3 normal, float upwardBias)
        {
            Vector3 horizontal = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.zero;
            Vector3 dir = (Vector3.up * upwardBias) + (horizontal * 0.45f);
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.up;
        }

        private static Color SmokeColor(AssemblyWorkVfxKind kind, float alpha) => kind switch
        {
            AssemblyWorkVfxKind.Glass => new Color(0.84f, 0.90f, 0.94f, alpha * 0.85f),
            AssemblyWorkVfxKind.Wood => new Color(0.68f, 0.56f, 0.42f, alpha * 1.05f),
            AssemblyWorkVfxKind.Electronics or AssemblyWorkVfxKind.Wiring => new Color(0.72f, 0.76f, 0.80f, alpha),
            _ => new Color(0.76f, 0.75f, 0.72f, alpha),
        };

        private static bool EnsureSmokeMaterial()
        {
            if (SharedSmokeMaterial != null)
            {
                return true;
            }

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return false;
            }

            Shader shader = Resources.Load<Shader>("StructuralDamage/CollapseDust");
            if (shader == null || !shader.isSupported)
            {
                return false;
            }

            SharedSmokeMaterial = new Material(shader)
            {
                name = "Assembly work smoke",
                hideFlags = HideFlags.HideAndDontSave,
            };
            return true;
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            SharedSmokeMaterial = null;
            return 0;
        }
    }
}
