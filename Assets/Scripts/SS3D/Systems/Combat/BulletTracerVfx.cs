#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra;
using SS3D.Systems.Combat.Interactions;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// One tracer in flight: a line that runs from the muzzle to the round's end point, with the air shell and wake its gun's
    /// <see cref="ShotTracer"/> asks for. Client-local, with no collider. The inspector's preview draws with the same
    /// <see cref="Dress"/> and <see cref="Draw"/>, so it shows what a shot shows.
    /// </summary>
    public sealed class BulletTracerVfx : MonoBehaviour
    {
        /// <summary>A shot at something against the muzzle has no path to show.</summary>
        private const float MinDistance = 0.5f;

        /// <summary>The longest step of the flight: a hitch must not skip the whole line.</summary>
        private const float MaxStepSeconds = 1f / 30f;

        /// <summary>The line leaves the barrel straight and takes on its shape over this far.</summary>
        private const float MuzzleSteadyMetres = 0.4f;

        private const int MinPoints = 12;
        private const int MaxPoints = 128;
        private const int PointsPerBend = 8;

        private static readonly int SoftnessId = Shader.PropertyToID("_Softness");
        private static readonly int HollowId = Shader.PropertyToID("_Hollow");
        private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");
        private static readonly int DistortionId = Shader.PropertyToID("_Distortion");
        private static readonly GradientColorKey[] ColorKeys = new GradientColorKey[2];
        private static readonly GradientAlphaKey[] AlphaKeys = new GradientAlphaKey[2];
        private static Material LineMaterial;
        private static Material HazeMaterial;
        private static MaterialPropertyBlock SharedBlock;

        private ShotTracer _look;
        private LineRenderer _core;
        private LineRenderer _shell;
        private LineRenderer _haze;
        private LineRenderer _wake;

        // A shot's own flight; the preview leaves these alone and calls Draw itself.
        private bool _flying;
        private Vector3 _from;
        private Vector3 _direction;
        private float _distance;
        private float _head;
        private float _seed;

        public static void Play(ShotTracer look, Vector3 from, Vector3 to)
        {
            Vector3 path = to - from;
            float distance = path.magnitude;
            if (!MuzzleFlashVfx.IsSupported || distance < MinDistance)
            {
                return;
            }

            BulletTracerVfx tracer = new GameObject("BulletTracer").AddComponent<BulletTracerVfx>();
            if (!tracer.Dress(look))
            {
                tracer.gameObject.Dispose(true);
                return;
            }

            tracer._flying = true;
            tracer._from = from;
            tracer._direction = path / distance;
            tracer._distance = distance;
            tracer._seed = Random.Range(0f, 100f);
            // Part way out on the first frame it is drawn, so the shortest shot still shows.
            tracer._head = Mathf.Min(distance, look.Length * 0.5f);
            tracer.Draw(from, tracer._direction, distance, tracer._head, Time.time, tracer._seed);
        }

        /// <summary>What the shot with this <paramref name="seed"/> has its length, speed and bend multiplied by.</summary>
        public static float Scale(ShotTracer look, float seed) => 1f + (look.Variation * Mathf.Sin(seed * 12.9898f));

        /// <summary>How far a shot's head travels before the last of it (line or wake) is gone.</summary>
        public static float Reach(ShotTracer look, float distance, float seed)
        {
            float scale = Scale(look, seed);
            return distance + Mathf.Max(look.Length * scale, look.Speed * scale * look.WakeSeconds);
        }

        /// <summary>Gives the lines the look of <paramref name="look"/>; false when a shader is missing.</summary>
        public bool Dress(ShotTracer look)
        {
            if (!TryGetMaterial(ref LineMaterial, "Combat/BulletTracer") || !TryGetMaterial(ref HazeMaterial, "Combat/BulletTracerHaze"))
            {
                return false;
            }

            _look = look;
            _core = Layer(_core, "Line", LineMaterial, 1, true);
            _core.colorGradient = look.LineColor;
            _core.widthCurve = look.WidthProfile;
            _core.widthMultiplier = look.Width;
            Tune(_core, look.Softness, 0f, look.Brightness);

            _shell = Layer(_shell, "Air Shell", LineMaterial, 0, look.AirShell && look.ShellColor.a > 0f);
            if (_shell != null)
            {
                _shell.widthCurve = look.ShellProfile;
                _shell.widthMultiplier = look.ShellWidth;
                Fade(_shell, look.ShellColor, 0f, look.ShellColor.a);
                Tune(_shell, 0.5f, look.ShellRim, 1f);
            }

            _haze = Layer(_haze, "Heat Haze", HazeMaterial, -1, look.AirShell && look.ShellDistortion > 0f);
            if (_haze != null)
            {
                _haze.widthCurve = look.ShellProfile;
                _haze.widthMultiplier = look.ShellWidth;
                Fade(_haze, Color.white, 0f, 1f);
                Block().SetFloat(DistortionId, look.ShellDistortion);
                _haze.SetPropertyBlock(SharedBlock);
            }

            _wake = Layer(_wake, "Wake", LineMaterial, 0, look.WakeSeconds > 0f);
            if (_wake != null)
            {
                Tune(_wake, 0.8f, 0f, 1f);
            }

            return true;
        }

        /// <summary>
        /// Lays the lines along the shot with the leading end <paramref name="head"/> metres out (it may be past
        /// <paramref name="distance"/>: the tail and the wake are still arriving). <paramref name="time"/> turns the shape,
        /// <paramref name="seed"/> is what differs from one shot to the next.
        /// </summary>
        public void Draw(Vector3 from, Vector3 direction, float distance, float head, float time, float seed)
        {
            float scale = Scale(_look, seed);
            float length = _look.Length * scale;
            float tail = Mathf.Clamp(head - length, 0f, distance);
            float nose = Mathf.Clamp(head, 0f, distance);
            Shot shot = new(from, direction, head, length, scale, time, seed);

            Lay(_core, shot, tail, nose);
            Lay(_shell, shot, tail, nose);
            Lay(_haze, shot, tail, nose);

            if (_wake == null || !_wake.gameObject.activeSelf)
            {
                return;
            }

            // The wake at a point is as old as the time since the head passed it, so it fades and spreads evenly from the
            // muzzle end to the fresh end.
            float fadeMetres = Mathf.Max(0.01f, _look.Speed * scale * _look.WakeSeconds);
            float start = Mathf.Clamp(head - fadeMetres, 0f, distance);
            float oldest = Mathf.Clamp01((head - start) / fadeMetres);
            float newest = Mathf.Clamp01((head - nose) / fadeMetres);
            _wake.widthCurve = AnimationCurve.Linear(0f, Mathf.Lerp(1f, _look.WakeSpread, oldest), 1f, Mathf.Lerp(1f, _look.WakeSpread, newest));
            _wake.widthMultiplier = _look.WakeWidth;
            Fade(_wake, _look.WakeColor, _look.WakeColor.a * (1f - oldest), _look.WakeColor.a * (1f - newest));
            Lay(_wake, shot, start, nose);
        }

        /// <summary>Shows or hides the whole tracer (the preview's pause between shots).</summary>
        public void SetShown(bool shown)
        {
            foreach (LineRenderer line in GetComponentsInChildren<LineRenderer>(true))
            {
                line.forceRenderingOff = !shown;
            }
        }

        private static bool TryGetMaterial(ref Material material, string shaderPath)
        {
            if (material != null)
            {
                return true;
            }

            Shader shader = Resources.Load<Shader>(shaderPath);
            if (shader == null)
            {
                return false;
            }

            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return true;
        }

        private static MaterialPropertyBlock Block()
        {
            SharedBlock ??= new MaterialPropertyBlock();
            SharedBlock.Clear();
            return SharedBlock;
        }

        private static void Tune(LineRenderer line, float softness, float hollow, float brightness)
        {
            MaterialPropertyBlock block = Block();
            block.SetFloat(SoftnessId, softness);
            block.SetFloat(HollowId, hollow);
            block.SetFloat(BrightnessId, brightness);
            line.SetPropertyBlock(block);
        }

        private static void Fade(LineRenderer line, Color color, float startAlpha, float endAlpha)
        {
            ColorKeys[0] = new GradientColorKey(color, 0f);
            ColorKeys[1] = new GradientColorKey(color, 1f);
            AlphaKeys[0] = new GradientAlphaKey(startAlpha, 0f);
            AlphaKeys[1] = new GradientAlphaKey(endAlpha, 1f);
            Gradient gradient = new();
            gradient.SetKeys(ColorKeys, AlphaKeys);
            line.colorGradient = gradient;
        }

        /// <summary>The layer's line, made the first time it is wanted and switched off while it is not.</summary>
        private LineRenderer Layer(LineRenderer line, string layerName, Material material, int order, bool wanted)
        {
            if (line == null)
            {
                if (!wanted)
                {
                    return null;
                }

                GameObject host = new(layerName) { hideFlags = gameObject.hideFlags };
                host.transform.SetParent(transform, false);
                line = host.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.numCapVertices = 2;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.sharedMaterial = material;
                line.sortingOrder = order;
            }

            line.gameObject.SetActive(wanted);
            return line;
        }

        private void Lay(LineRenderer line, in Shot shot, float start, float end)
        {
            if (line == null || !line.gameObject.activeSelf)
            {
                return;
            }

            line.enabled = end - start > 0.001f;
            if (!line.enabled)
            {
                return;
            }

            // Enough points to follow the bends, and enough on a straight line for the colour and width along it to show.
            int points = _look.Shape == TracerShape.Straight
                ? MinPoints
                : Mathf.Clamp(Mathf.CeilToInt((end - start) / Mathf.Max(0.02f, _look.Wavelength) * PointsPerBend) + 1, MinPoints, MaxPoints);
            line.positionCount = points;
            Vector3 side = Vector3.Cross(shot.Direction, Mathf.Abs(shot.Direction.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            Vector3 up = Vector3.Cross(side, shot.Direction);
            for (int i = 0; i < points; i++)
            {
                float along = Mathf.Lerp(start, end, i / (points - 1f));
                line.SetPosition(i, shot.From + (shot.Direction * along) + Bend(shot, along, side, up));
            }
        }

        /// <summary>How far off the straight path the line is <paramref name="along"/> metres out.</summary>
        private Vector3 Bend(in Shot shot, float along, Vector3 side, Vector3 up)
        {
            if (_look.Shape == TracerShape.Straight)
            {
                return Vector3.zero;
            }

            float behindHead = Mathf.Clamp01((shot.Head - along) / Mathf.Max(0.01f, shot.Length));
            float reach = Mathf.Lerp(behindHead, 1f, _look.HeadWobble) * Mathf.Clamp01(along / MuzzleSteadyMetres);
            float amplitude = _look.Amplitude * shot.Scale * reach;
            float bends = along / Mathf.Max(0.02f, _look.Wavelength);
            switch (_look.Shape)
            {
                case TracerShape.Wave:
                {
                    return side * (Mathf.Sin(((bends - (shot.Time * _look.Spin)) * Mathf.PI * 2f) + shot.Seed) * amplitude);
                }

                case TracerShape.Spiral:
                {
                    float angle = ((bends - (shot.Time * _look.Spin)) * Mathf.PI * 2f) + shot.Seed;
                    return ((side * Mathf.Cos(angle)) + (up * Mathf.Sin(angle))) * amplitude;
                }

                default:
                {
                    // Straight runs between corners that jump to new places a few times a second.
                    float corner = Mathf.Floor(bends);
                    float jump = Mathf.Floor(shot.Time * _look.Spin);
                    Vector2 offset = Vector2.Lerp(Corner(corner, jump, shot.Seed), Corner(corner + 1f, jump, shot.Seed), bends - corner);
                    return ((side * offset.x) + (up * offset.y)) * amplitude;
                }
            }
        }

        // A fixed pseudo-random point in the square from -1 to 1, without touching the game's random state.
        private static Vector2 Corner(float corner, float jump, float seed)
        {
            float x = Mathf.Sin((corner * 12.9898f) + (jump * 78.233f) + seed) * 43758.5453f;
            float y = Mathf.Sin((corner * 39.3467f) + (jump * 11.135f) + seed) * 24634.6345f;
            return new Vector2(((x - Mathf.Floor(x)) * 2f) - 1f, ((y - Mathf.Floor(y)) * 2f) - 1f);
        }

        private void Update()
        {
            if (!_flying)
            {
                return;
            }

            // The gun can be gone before its last shot has arrived.
            if (_look == null || _look.Speed <= 0f || _head >= Reach(_look, _distance, _seed))
            {
                gameObject.Dispose(true);
                return;
            }

            _head += _look.Speed * Scale(_look, _seed) * Mathf.Min(Time.deltaTime, MaxStepSeconds);
            Draw(_from, _direction, _distance, _head, Time.time, _seed);
        }

        /// <summary>What every layer of one drawing shares.</summary>
        private readonly struct Shot
        {
            public readonly Vector3 From;
            public readonly Vector3 Direction;
            public readonly float Head;
            public readonly float Length;
            public readonly float Scale;
            public readonly float Time;
            public readonly float Seed;

            public Shot(Vector3 from, Vector3 direction, float head, float length, float scale, float time, float seed)
            {
                From = from;
                Direction = direction;
                Head = head;
                Length = length;
                Scale = scale;
                Time = time;
                Seed = seed;
            }
        }
    }
}
