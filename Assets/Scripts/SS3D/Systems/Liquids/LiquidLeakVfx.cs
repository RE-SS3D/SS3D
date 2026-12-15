using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Audio;
using UnityEngine;
using UnityEngine.Rendering;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client-side visuals and splash sounds for a <see cref="LeakableLiquidContainer"/>: renders a continuous
    /// ballistic <see cref="LiquidStream"/> from every puncture hole and open tap, emits landing splash droplets
    /// via <see cref="LiquidDrops"/>, and plays subtle liquid splash sounds while flowing.
    /// Zero-cost early-out when intact or empty.
    /// </summary>
    [RequireComponent(typeof(LeakableLiquidContainer))]
    public sealed class LiquidLeakVfx : MonoBehaviour
    {
        private const float SplashDropInterval = 0.09f;
        private const float SplashSoundInterval = 0.55f;

        private readonly List<LiquidStream> _holeStreams = new();
        private LeakableLiquidContainer _source;
        private LiquidStream _tapStream;
        private bool _headless;
        private bool _anyVisible;
        private float _nextDropAt;
        private float _nextSoundAt;

        private void Awake()
        {
            _source = GetComponent<LeakableLiquidContainer>();
            _headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        }

        private void LateUpdate()
        {
            if (_headless || _source == null)
                return;

            bool flowing = !_source.IsRuptured && _source.LeakLevel > 0f;
            if (!flowing && !_anyVisible)
                return;

            Color colour = _source.LiquidColor;
            float fill = _source.FillFraction;
            bool nowVisible = false;
            float now = Time.time;
            bool emitDrops = flowing && now >= _nextDropAt;
            if (emitDrops)
                _nextDropAt = now + SplashDropInterval;

            Vector3 soundOrigin = transform.position;
            bool hasSoundOrigin = false;

            // Open tap stream.
            if (flowing && _source.HasTap && _source.IsTapOpen)
            {
                _tapStream ??= new LiquidStream(transform);
                Vector3 from = transform.TransformPoint(_source.TapLocalPoint);
                Vector3 dir = transform.TransformDirection(_source.TapLocalDirection);
                Vector3 velocity = LiquidLeakRules.ComputeTapVelocity(dir, fill);
                float flight = LiquidDrops.Land(from, velocity, out Vector3 landed, out float seconds) ? seconds : 0.45f;
                _tapStream.SetFlow(velocity, flight, colour);
                _tapStream.Tick(from);
                nowVisible |= _tapStream.IsVisible;

                if (emitDrops)
                    EmitLandingDroplet(landed, colour);

                soundOrigin = landed;
                hasSoundOrigin = true;
            }
            else if (_tapStream != null)
            {
                _tapStream.End();
                _tapStream.Tick(transform.TransformPoint(_source.TapLocalPoint));
                nowVisible |= _tapStream.IsVisible;
            }

            // Puncture hole streams.
            int holes = _source.Holes.Count;
            while (_holeStreams.Count < holes)
                _holeStreams.Add(new LiquidStream(transform));

            for (int i = 0; i < _holeStreams.Count; i++)
            {
                LiquidStream stream = _holeStreams[i];
                if (flowing && i < holes)
                {
                    LiquidLeakHole hole = _source.Holes[i];
                    Vector3 from = transform.TransformPoint(hole.LocalPoint);
                    Vector3 normal = transform.TransformDirection(hole.LocalNormal);
                    Vector3 velocity = LiquidLeakRules.ComputePunctureVelocity(normal, fill);
                    float flight = LiquidDrops.Land(from, velocity, out Vector3 landed, out float seconds) ? seconds : 0.5f;
                    stream.SetFlow(velocity, flight, colour);
                    stream.Tick(from);
                    nowVisible |= stream.IsVisible;

                    if (emitDrops)
                        EmitLandingDroplet(landed, colour);

                    if (!hasSoundOrigin)
                    {
                        soundOrigin = landed;
                        hasSoundOrigin = true;
                    }
                }
                else
                {
                    stream.End();
                    Vector3 fallback = i < holes ? transform.TransformPoint(_source.Holes[i].LocalPoint) : transform.position;
                    stream.Tick(fallback);
                    nowVisible |= stream.IsVisible;
                }
            }

            if (flowing && hasSoundOrigin && now >= _nextSoundAt)
            {
                _nextSoundAt = now + SplashSoundInterval;
                PlayLeakSound(soundOrigin, _source.LeakLevel);
            }

            _anyVisible = nowVisible;
        }

        private static void EmitLandingDroplet(Vector3 landed, Color colour)
        {
            Vector3 bounce = new(Random.Range(-0.55f, 0.55f), Random.Range(0.45f, 0.95f), Random.Range(-0.55f, 0.55f));
            LiquidDrops.Throw(landed + Vector3.up * 0.03f, bounce, Random.Range(0.025f, 0.05f), colour, 0.25f);
        }

        private static void PlayLeakSound(Vector3 at, float level)
        {
            if (!SubSystems.TryGet(out AudioSubSystem audio))
                return;

            float volume = Mathf.Lerp(0.14f, 0.34f, level);
            audio.PlayAudioSourceLocal(AudioType.Sfx, FloorLiquidAudio.Splash, at, null, false,
                volume, Random.Range(1.05f, 1.35f), 0.8f, 9f);
        }
    }
}
