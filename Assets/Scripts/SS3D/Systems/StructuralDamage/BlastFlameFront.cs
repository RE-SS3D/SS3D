#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra;
using System.Collections;
using System.Collections.Generic;
using SS3D.Rendering.URP;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// A brief sheet of flame over every tile a blast reached (<see cref="BlastFlameTiles"/>), catching outward from the
    /// epicenter one tile per <see cref="BlastFlameTiles.HopSeconds"/>. It follows the blast's real shape, so fire
    /// runs down a corridor and stops at a wall that held. Aboard a shuttle it flies and turns with the deck. Client presentation only.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlastFlameFront : MonoBehaviour
    {
        /// <summary>Seconds a tile's flames last.</summary>
        public const float MinLifetime = 0.35f;
        public const float MaxLifetime = 0.7f;

        private const int ParticlesPerTile = 3;

        private static Material SharedMaterial;
        private ParticleSystem _particles;

        public static void Spawn(Vector3 epicenter, byte[] packedTiles, MapFrame frame)
        {
            List<BlastFlameTiles.Flame> flames = BlastFlameTiles.Unpack(packedTiles);
            if (flames.Count == 0 || !EnsureMaterial())
                return;

            GameObject root = new("BlastFlameFront");
            root.transform.SetPositionAndRotation(epicenter, frame.ToWorld(Quaternion.identity));
            frame.Adopt(root.transform);
            root.AddComponent<BlastFlameFront>().Play(flames);
        }

        private void Play(List<BlastFlameTiles.Flame> flames)
        {
            flames.Sort((a, b) => a.Delay.CompareTo(b.Delay));
            _particles = gameObject.AddComponent<ParticleSystem>();
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = _particles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = flames.Count * ParticlesPerTile;
            main.gravityModifier = -0.12f;

            var emission = _particles.emission;
            emission.enabled = false;
            var shape = _particles.shape;
            shape.enabled = false;

            var colour = _particles.colorOverLifetime;
            colour.enabled = true;
            colour.color = FlameParticleStyle.Fade(Color.white, Color.white, 1f, 0.08f, 0.5f);

            var size = _particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.25f, 1f), new Keyframe(1f, 1.25f)));

            FlameParticleStyle.Paint(GetComponent<ParticleSystemRenderer>(), SharedMaterial, FlameParticleStyle.Kind.Jet);

            _particles.Play();
            StartCoroutine(Ignite(flames));
        }

        private IEnumerator Ignite(List<BlastFlameTiles.Flame> flames)
        {
            float start = Time.time;
            int next = 0;
            while (next < flames.Count)
            {
                float elapsed = Time.time - start;
                while (next < flames.Count && flames[next].Delay <= elapsed)
                    EmitTile(flames[next++]);
                yield return null;
            }

            yield return new WaitForSeconds(MaxLifetime + 0.1f);
            gameObject.Dispose(true);
        }

        private void EmitTile(BlastFlameTiles.Flame flame)
        {
            // Weak edge tiles get smaller, shorter flames, so the fire thins out where the blast ran out.
            float strength = Mathf.Sqrt(flame.Strength);
            Vector3 centre = new(flame.Offset.x, 0f, flame.Offset.y);
            for (int i = 0; i < ParticlesPerTile; i++)
            {
                var emit = new ParticleSystem.EmitParams
                {
                    position = centre + new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(0.25f, 0.9f),
                        Random.Range(-0.35f, 0.35f)),
                    velocity = new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(0.6f, 1.6f), Random.Range(-0.3f, 0.3f)),
                    startSize = Mathf.Lerp(0.55f, 1.35f, strength) * Random.Range(0.8f, 1.15f),
                    startLifetime = Mathf.Lerp(MinLifetime, MaxLifetime, strength) * Random.Range(0.85f, 1.1f),
                    startColor = Color.white,
                    rotation = Random.Range(0f, 360f),
                };
                _particles.Emit(emit, 1);
            }
        }

        private static bool EnsureMaterial()
        {
            if (SharedMaterial != null)
                return true;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return false;

            SharedMaterial = FlameParticleStyle.CreateMaterial(FlameParticleStyle.Kind.Jet, 0.8f);
            return SharedMaterial != null;
        }
    }
}
