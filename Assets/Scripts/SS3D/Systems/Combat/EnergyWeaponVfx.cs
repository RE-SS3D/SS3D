#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra;
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Combat
{
    public enum RangedVisualStyle : byte
    {
        Ballistic = 0,
        Laser = 1,
        Ion = 2,
        Taser = 3,
        Flame = 4,

        /// <summary>An emitter's beam (supermatter engine): a green laser.</summary>
        Emitter = 5,

        /// <summary>A supermatter arc: a jagged bolt that flickers for /tg/'s half second.</summary>
        SupermatterArc = 6,
    }

    /// <summary>Bounded, client-only shot presentation. Endpoints come from the authoritative hitscan.</summary>
    public sealed class EnergyWeaponVfx : MonoBehaviour
    {
        // Room for a supermatter's worst step (20 bolts) on top of a firefight.
        private const int Capacity = 48;
        private const int Segments = 48;
        private static readonly List<EnergyWeaponVfx> Active = new();
        private static Material SharedMaterial;

        /// <summary>Local look-development override; never changes damage or server weapon state.</summary>
        public static RangedVisualStyle? PreviewStyle { get; set; }

        private Transform _muzzle;
        private Vector3 _origin;
        private Vector3 _end;
        private Vector3 _normal;
        private RangedVisualStyle _style;
        private bool _hit;
        private float _age;
        private float _lifetime;
        private Color _color;
        private LineRenderer _halo;
        private LineRenderer _core;
        private LineRenderer _ring;
        private LineRenderer _branch;
        private Light _flash;
        private Light _impactLight;
        private readonly Vector3[] _points = new Vector3[Segments + 1];
        private readonly Vector3[] _ringPoints = new Vector3[33];

        [SessionReset(StateScope.Domain)]
        private static int ResetState()
        {
            Active.Clear();
            PreviewStyle = null;
            if (SharedMaterial != null) Destroy(SharedMaterial);
            SharedMaterial = null;
            return 0;
        }

        public static void Play(RangedVisualStyle style, Transform muzzle, Vector3 origin,
            Vector3 endpoint, bool hasImpact, Vector3 impactNormal)
        {
            if (style == RangedVisualStyle.Ballistic || !MuzzleFlashVfx.IsSupported) return;
            if (SharedMaterial == null)
            {
                Shader shader = Resources.Load<Shader>("Combat/EnergyWeapon");
                if (shader == null) return;
                SharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            if (Active.Count >= Capacity)
            {
                EnergyWeaponVfx oldest = Active[0];
                Active.RemoveAt(0);
                if (oldest != null)
                {
                    oldest.gameObject.SetActive(false);
                    oldest.gameObject.Dispose(true);
                }
            }

            EnergyWeaponVfx effect = new GameObject($"EnergyShot_{style}").AddComponent<EnergyWeaponVfx>();
            effect._style = style;
            effect._muzzle = muzzle;
            effect._origin = origin;
            effect._end = endpoint;
            effect._hit = hasImpact;
            effect._normal = impactNormal.sqrMagnitude > 0.001f ? impactNormal.normalized : Vector3.up;
            effect._lifetime = style switch
            {
                RangedVisualStyle.Laser => 0.16f,
                RangedVisualStyle.Ion => 0.32f,
                RangedVisualStyle.Emitter => 0.55f,
                RangedVisualStyle.SupermatterArc => 0.5f,
                _ => 0.24f,
            };
            effect._color = style switch
            {
                RangedVisualStyle.Laser => new Color(3f, 0.08f, 0.03f),
                RangedVisualStyle.Ion => new Color(0.05f, 1.8f, 3f),
                RangedVisualStyle.Emitter => new Color(0.1f, 3f, 0.25f),
                RangedVisualStyle.SupermatterArc => new Color(2.4f, 2f, 3f),
                _ => new Color(0.6f, 0.8f, 3f),
            };
            effect._halo = effect.MakeLine("Glow", Segments + 1);
            effect._core = effect.MakeLine("Core", Segments + 1);
            effect._ring = effect.MakeLine("Impact", 33);
            effect._ring.enabled = hasImpact;
            effect._branch = effect.MakeLine("ArcBranch", 9);
            effect._branch.enabled = style == RangedVisualStyle.Taser;
            effect._flash = effect.gameObject.AddComponent<Light>();
            effect._flash.color = effect._color / 3f;
            effect._flash.range = style == RangedVisualStyle.Emitter ? 3f : 1.5f;
            effect._flash.shadows = LightShadows.None;
            if (style == RangedVisualStyle.Emitter && hasImpact)
            {
                // An emitter shot is engine-room theatre: light the spot it lands on as well as the muzzle.
                GameObject impact = new("ImpactLight");
                impact.transform.SetParent(effect.transform, false);
                effect._impactLight = impact.AddComponent<Light>();
                effect._impactLight.color = effect._color / 3f;
                effect._impactLight.range = 3f;
                effect._impactLight.shadows = LightShadows.None;
            }
            Active.Add(effect);
            effect.Draw();
        }

        private LineRenderer MakeLine(string name, int count)
        {
            GameObject host = new(name);
            host.transform.SetParent(transform, false);
            LineRenderer line = host.AddComponent<LineRenderer>();
            line.sharedMaterial = SharedMaterial;
            line.useWorldSpace = true;
            line.positionCount = count;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 3;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= _lifetime) { gameObject.Dispose(true); return; }
            Draw();
        }

        private void Draw()
        {
            Vector3 start = _muzzle != null ? _muzzle.position : _origin;
            Vector3 delta = _end - start;
            Vector3 forward = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(forward, Mathf.Abs(forward.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            Vector3 up = Vector3.Cross(right, forward);
            float progress = Mathf.Clamp01(_age / _lifetime);
            float fade = Fade(_style, progress);
            int tick = Mathf.FloorToInt(_age * 40f);
            for (int i = 0; i <= Segments; i++)
            {
                float t = i / (float)Segments;
                Vector3 point = Vector3.Lerp(start, _end, t);
                float envelope = Mathf.Sin(t * Mathf.PI);
                if (_style == RangedVisualStyle.Ion)
                {
                    float phase = t * Mathf.PI * 20f - _age * 55f;
                    point += (right * Mathf.Cos(phase) + up * Mathf.Sin(phase)) * (0.055f * envelope);
                }
                else if (IsJagged(_style) && i > 0 && i < Segments)
                {
                    // Deterministic local noise; do not perturb Unity's gameplay random state.
                    float x = Mathf.PerlinNoise(i * 7.13f, tick * 2.31f) * 2f - 1f;
                    float y = Mathf.PerlinNoise(i * 3.77f, tick * 5.17f + 10f) * 2f - 1f;
                    float amplitude = _style == RangedVisualStyle.SupermatterArc ? 0.06f * delta.magnitude : 0.16f;
                    point += (right * x + up * y) * (amplitude * envelope);
                }
                _points[i] = point;
            }
            _halo.SetPositions(_points);
            _core.SetPositions(_points);
            bool emitter = _style == RangedVisualStyle.Emitter;
            // The emitter beam swells slightly as it fires and keeps a thick green body around a white-hot core.
            float swell = emitter ? 1f + 0.25f * Mathf.Sin(Mathf.Min(progress * 3f, 1f) * Mathf.PI) : 1f;
            SetAppearance(_halo, (emitter ? 0.32f : _style == RangedVisualStyle.Laser ? 0.12f : 0.2f) * swell, _color,
                fade * (emitter ? 0.6f : 0.45f));
            SetAppearance(_core, (emitter ? 0.075f : IsJagged(_style) ? 0.018f : 0.025f) * swell,
                Color.Lerp(_color, Color.white * 3f, 0.8f), fade);

            if (_style == RangedVisualStyle.Taser)
            {
                Vector3 fork = _points[Segments * 2 / 3];
                for (int i = 0; i < 9; i++)
                {
                    float t = i / 8f;
                    Vector3 point = Vector3.Lerp(fork, _end, t)
                        + right * (Mathf.Sin(t * Mathf.PI) * 0.24f)
                        + up * (Mathf.Sin(i * 13f + tick) * Mathf.Sin(t * Mathf.PI) * 0.09f);
                    _branch.SetPosition(i, point);
                }
                SetAppearance(_branch, 0.018f, _color, fade * 0.8f);
            }

            // Expanding surface-oriented corona, only for an actual contact (never on a miss).
            Vector3 tangent = Vector3.Cross(_normal, Mathf.Abs(_normal.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            Vector3 bitangent = Vector3.Cross(_normal, tangent);
            float radius = Mathf.Lerp(emitter ? 0.08f : 0.035f, _style switch
            {
                RangedVisualStyle.Ion => 0.4f,
                RangedVisualStyle.Emitter => 0.6f,
                _ => 0.2f,
            }, progress);
            for (int i = 0; i < _ringPoints.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / (_ringPoints.Length - 1);
                _ringPoints[i] = _end + _normal * 0.015f
                    + (tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle)) * radius;
            }
            _ring.SetPositions(_ringPoints);
            SetAppearance(_ring, (emitter ? 0.1f : 0.045f) * (1f - progress), _color, fade);
            transform.position = start;
            _flash.intensity = (emitter ? 10f : 4f) * fade;
            if (_impactLight != null)
            {
                _impactLight.transform.position = _end + _normal * 0.2f;
                _impactLight.intensity = 12f * fade;
            }
        }

        // Most shots fade from the first frame; the emitter beam holds at full strength for a third of its life so
        // it reads as a solid bolt before it dies away.
        private static float Fade(RangedVisualStyle style, float progress)
        {
            if (style == RangedVisualStyle.Emitter)
            {
                if (progress < 0.35f)
                    return 1f;
                progress = (progress - 0.35f) / 0.65f;
            }

            return (1f - progress) * (1f - progress);
        }

        private static bool IsJagged(RangedVisualStyle style) => style is RangedVisualStyle.Taser or RangedVisualStyle.SupermatterArc;

        private static void SetAppearance(LineRenderer line, float width, Color color, float alpha)
        {
            line.widthMultiplier = width;
            color.a = alpha;
            line.startColor = color;
            line.endColor = color;
        }

        private void OnDestroy() => Active.Remove(this);
    }
}
