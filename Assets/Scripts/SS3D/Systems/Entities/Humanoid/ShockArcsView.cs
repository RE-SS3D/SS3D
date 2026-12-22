using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// What an electric shock looks like on the body: yellow arcs crawl along the limbs, jump between them and leap off
    /// into the air, sparks spit from where they end and a yellow light flickers round the body. It is fierce while the
    /// body is locked stiff (<see cref="Ragdoll.ServerShock"/>), then sputters out over <see cref="SputterSeconds"/>.
    /// Only a look: <see cref="Ragdoll"/> adds it at runtime on each client, it follows the bones wherever the spasm or the
    /// animator puts them, and it carries no network state. It draws with the taser bolt's additive line shader.
    /// </summary>
    [DefaultExecutionOrder(210)]
    [DisallowMultipleComponent]
    public sealed class ShockArcsView : MonoBehaviour
    {
        /// <summary>The most arcs on the body at once, while it is stiff.</summary>
        private const int ArcCount = 8;

        private const int ArcPoints = 12;

        /// <summary>How long the arcs keep sputtering, thinning out, once the body goes limp (seconds).</summary>
        private const float SputterSeconds = 2.5f;

        /// <summary>How often the arcs jump somewhere new (seconds): fast enough to read as crackling.</summary>
        private const float FlickerMinSeconds = 0.035f;

        private const float FlickerMaxSeconds = 0.075f;

        private const float GlowWidth = 0.075f;
        private const float CoreWidth = 0.014f;
        private const float LightRange = 2.8f;

        /// <summary>The light's flash in the first instant of the shock, before it settles into flickering.</summary>
        private const float PopIntensity = 9f;

        private const float PopSeconds = 0.12f;

        private static readonly Color GlowColour = new(1f, 0.78f, 0.1f);
        private static readonly Color CoreColour = new(1f, 0.97f, 0.72f);
        private static readonly Color LightColour = new(1f, 0.84f, 0.35f);

        // Spine, arms and legs, root to tip; a missing optional bone (shoulder, upper chest) is skipped.
        private static readonly HumanBodyBones[][] ChainBones =
        {
            new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head },
            new[] { HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand },
            new[] { HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand },
            new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot },
            new[] { HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot },
        };

        /// <summary>How far off each chain's bones the arcs run, roughly the limb's skin (metres).</summary>
        private static readonly float[] ChainRadius = { 0.15f, 0.065f, 0.065f, 0.085f, 0.085f };

        // A look only: never draw on Unity's shared Random, which gameplay rolls use.
        private readonly System.Random _random = new();
        private readonly Vector3[] _points = new Vector3[ArcPoints];

        private Transform[][] _chains;
        private float[] _radius;
        private Transform _hips;
        private Transform _chest;
        private Arc[] _arcs;
        private LineRenderer[] _glow;
        private LineRenderer[] _core;
        private Light _light;
        private ParticleSystem _sparks;
        private Material _material;
        private float _start;
        private float _stiffSeconds;
        private float _nextFlicker;
        private float _lightLevel;
        private bool _sparkThisFrame;

        private struct Arc
        {
            public bool Live;
            public bool Leap;
            public bool SameChain;
            public int ChainA;
            public int ChainB;
            public float TA;
            public float TB;
            public float AngleA;
            public float AngleB;
            public float Reach;
            public float Brightness;
            public Vector3 LeapDirection;
            public Vector2[] Jag;
        }

        /// <summary>Starts (or restarts) the arcs on the body <paramref name="animator"/> poses: fierce for <paramref name="stiffSeconds"/>.</summary>
        public void Begin(Animator animator, float stiffSeconds)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !TryBuild(animator))
            {
                enabled = false;
                return;
            }

            _start = Time.time;
            _stiffSeconds = Mathf.Max(0.05f, stiffSeconds);
            _nextFlicker = 0f;
            enabled = true;
        }

        private void LateUpdate()
        {
            float elapsed = Time.time - _start;
            bool stiff = elapsed < _stiffSeconds;
            float strength = stiff ? 1f : 1f - ((elapsed - _stiffSeconds) / SputterSeconds);
            if (strength <= 0f || _hips == null)
            {
                enabled = false;
                return;
            }

            if (Time.time >= _nextFlicker)
            {
                _nextFlicker = Time.time + Range(FlickerMinSeconds, FlickerMaxSeconds);
                Reroll(strength, stiff);
            }

            int live = 0;
            for (int i = 0; i < ArcCount; i++)
            {
                if (_arcs[i].Live)
                {
                    DrawArc(i, strength);
                    live++;
                }
            }

            DrawLight(elapsed, live);
            _sparkThisFrame = false;
        }

        private void OnDisable() => Hide();

        private void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
            }
        }

        /// <summary>A new set of arcs: many while stiff, then fewer and rarer as it sputters out.</summary>
        private void Reroll(float strength, bool stiff)
        {
            int count;
            if (stiff)
            {
                count = _random.Next(4, ArcCount + 1);
            }
            else
            {
                count = _random.NextDouble() < 0.25 + (0.6 * strength) ? _random.Next(1, 2 + Mathf.CeilToInt(3f * strength)) : 0;
            }

            for (int i = 0; i < ArcCount; i++)
            {
                ref Arc arc = ref _arcs[i];
                arc.Live = i < count;
                if (!arc.Live)
                {
                    _glow[i].positionCount = 0;
                    _core[i].positionCount = 0;
                    continue;
                }

                arc.ChainA = _random.Next(_chains.Length);
                arc.TA = Range(0f, 1f);
                arc.AngleA = Range(0f, Mathf.PI * 2f);
                arc.Brightness = Range(0.55f, 1f);
                double kind = _random.NextDouble();
                arc.Leap = kind < 0.3;
                arc.SameChain = !arc.Leap && kind < 0.75;
                if (arc.Leap)
                {
                    arc.Reach = Range(0.12f, 0.32f);
                    arc.LeapDirection = RandomUnit();
                }
                else if (arc.SameChain)
                {
                    arc.ChainB = arc.ChainA;
                    arc.TB = Mathf.Clamp01(arc.TA + (Range(0.25f, 0.6f) * (_random.Next(2) == 0 ? -1f : 1f)));
                    arc.AngleB = arc.AngleA + Range(-1.2f, 1.2f);
                }
                else
                {
                    arc.ChainB = (arc.ChainA + _random.Next(1, _chains.Length)) % _chains.Length;
                    arc.TB = Range(0f, 1f);
                    arc.AngleB = Range(0f, Mathf.PI * 2f);
                }

                for (int p = 0; p < ArcPoints; p++)
                {
                    arc.Jag[p] = new Vector2(Range(-1f, 1f), Range(-1f, 1f));
                }

                _glow[i].positionCount = ArcPoints;
                _core[i].positionCount = ArcPoints;
            }

            _sparkThisFrame = true;
        }

        private void DrawArc(int index, float strength)
        {
            ref Arc arc = ref _arcs[index];
            Vector3 start = SurfacePoint(arc.ChainA, arc.TA, arc.AngleA, out Vector3 outA);
            if (arc.SameChain)
            {
                // Crawling along the limb: every point sits on its skin, so it bends with the arm or leg.
                for (int p = 0; p < ArcPoints; p++)
                {
                    float t = p / (float)(ArcPoints - 1);
                    Vector3 surface = SurfacePoint(arc.ChainA, Mathf.Lerp(arc.TA, arc.TB, t), Mathf.Lerp(arc.AngleA, arc.AngleB, t),
                        out Vector3 outward);
                    _points[p] = surface + (outward * (0.02f + (0.035f * Mathf.Abs(arc.Jag[p].x))))
                        + (Vector3.Cross(outward, Vector3.up).normalized * (0.03f * arc.Jag[p].y));
                }
            }
            else
            {
                Vector3 end;
                Vector3 bow;
                if (arc.Leap)
                {
                    Vector3 direction = ((outA * 0.75f) + (arc.LeapDirection * 0.45f)).normalized;
                    end = start + (direction * arc.Reach);
                    bow = Vector3.zero;
                }
                else
                {
                    end = SurfacePoint(arc.ChainB, arc.TB, arc.AngleB, out Vector3 outB);
                    // Jumping between limbs: bowed out from the body, never through it.
                    Vector3 away = outA + outB;
                    bow = (away.sqrMagnitude > 0.0001f ? away.normalized : outA) * (0.3f * Vector3.Distance(start, end));
                }

                Vector3 along = end - start;
                float length = along.magnitude;
                Vector3 forward = length > 0.0001f ? along / length : Vector3.up;
                Vector3 side = Vector3.Cross(forward, outA);
                side = side.sqrMagnitude > 0.0001f ? side.normalized : Vector3.Cross(forward, Vector3.up).normalized;
                Vector3 lift = Vector3.Cross(side, forward);
                float jag = 0.015f + (0.09f * length);
                for (int p = 0; p < ArcPoints; p++)
                {
                    float t = p / (float)(ArcPoints - 1);
                    float envelope = Mathf.Sin(t * Mathf.PI);
                    _points[p] = Vector3.Lerp(start, end, t) + (bow * envelope)
                        + (((side * arc.Jag[p].x) + (lift * arc.Jag[p].y)) * (jag * envelope));
                }
            }

            float alpha = arc.Brightness * Mathf.Lerp(0.45f, 1f, strength);
            Paint(_glow[index], GlowWidth * arc.Brightness, GlowColour, 0.5f * alpha);
            Paint(_core[index], CoreWidth, CoreColour, alpha);

            if (_sparkThisFrame && _random.NextDouble() < 0.6)
            {
                EmitSparks(_points[ArcPoints - 1], outA, _random.Next(2, 5));
            }
        }

        private void DrawLight(float elapsed, int liveArcs)
        {
            if (_light == null)
            {
                return;
            }

            if (_sparkThisFrame || elapsed < PopSeconds)
            {
                _lightLevel = elapsed < PopSeconds ? PopIntensity : liveArcs > 0 ? Range(1.5f, 5f) * (0.4f + (0.15f * liveArcs)) : 0f;
            }

            _light.transform.position = _chest != null ? _chest.position : _hips.position;
            _light.intensity = _lightLevel;
            BodyLight.Of(_light).Switch(_lightLevel > 0.01f);
        }

        /// <summary>
        /// A point on the skin of a chain: <paramref name="t"/> from its root (0) to its tip (1), <paramref name="angle"/>
        /// round it from the body's front. <paramref name="outward"/> points off the skin there.
        /// </summary>
        private Vector3 SurfacePoint(int chain, float t, float angle, out Vector3 outward)
        {
            Transform[] bones = _chains[chain];
            float total = 0f;
            for (int i = 0; i < bones.Length - 1; i++)
            {
                total += Vector3.Distance(bones[i].position, bones[i + 1].position);
            }

            float target = Mathf.Clamp01(t) * total;
            int segment = 0;
            float local = 0f;
            for (int i = 0; i < bones.Length - 1; i++)
            {
                float length = Vector3.Distance(bones[i].position, bones[i + 1].position);
                segment = i;
                if (target <= length || i == bones.Length - 2)
                {
                    local = length > 0.0001f ? Mathf.Clamp01(target / length) : 0f;
                    break;
                }

                target -= length;
            }

            Vector3 from = bones[segment].position;
            Vector3 to = bones[segment + 1].position;
            Vector3 axis = to - from;
            axis = axis.sqrMagnitude > 0.000001f ? axis.normalized : _hips.up;
            Vector3 reference = Mathf.Abs(Vector3.Dot(axis, _hips.forward)) > 0.9f ? _hips.up : _hips.forward;
            Vector3 across = Vector3.Cross(axis, reference).normalized;
            Vector3 round = Vector3.Cross(axis, across);
            outward = (across * Mathf.Cos(angle)) + (round * Mathf.Sin(angle));
            return Vector3.Lerp(from, to, local) + (outward * _radius[chain]);
        }

        private void EmitSparks(Vector3 position, Vector3 outward, int count)
        {
            if (_sparks == null)
            {
                return;
            }

            ParticleSystem.EmitParams spark = new() { position = position, applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                spark.velocity = ((outward * 0.6f) + (RandomUnit() * 0.7f) + (Vector3.up * 0.3f)).normalized * Range(0.8f, 2.6f);
                spark.startLifetime = Range(0.18f, 0.42f);
                spark.startSize = Range(0.012f, 0.026f);
                spark.startColor = Color.Lerp(CoreColour, GlowColour, Range(0f, 1f));
                _sparks.Emit(spark, 1);
            }
        }

        /// <summary>Finds the bones and makes the lines, light and sparks, once per body. False on a body it can't draw on.</summary>
        private bool TryBuild(Animator animator)
        {
            if (_arcs != null)
            {
                return _hips != null && _chains.Length > 0;
            }

            if (animator == null || !animator.isHuman)
            {
                return false;
            }

            Shader shader = Resources.Load<Shader>("Combat/EnergyWeapon");
            if (shader == null)
            {
                return false;
            }

            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            System.Collections.Generic.List<Transform[]> chains = new();
            System.Collections.Generic.List<float> radius = new();
            System.Collections.Generic.List<Transform> bones = new();
            for (int c = 0; c < ChainBones.Length; c++)
            {
                bones.Clear();
                foreach (HumanBodyBones bone in ChainBones[c])
                {
                    Transform found = animator.GetBoneTransform(bone);
                    if (found != null)
                    {
                        bones.Add(found);
                    }
                }

                if (bones.Count >= 2)
                {
                    chains.Add(bones.ToArray());
                    radius.Add(ChainRadius[c]);
                }
            }

            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            if (_chest == null)
            {
                _chest = animator.GetBoneTransform(HumanBodyBones.Spine);
            }
            _chains = chains.ToArray();
            _radius = radius.ToArray();
            _arcs = new Arc[ArcCount];
            _glow = new LineRenderer[ArcCount];
            _core = new LineRenderer[ArcCount];
            for (int i = 0; i < ArcCount; i++)
            {
                _arcs[i].Jag = new Vector2[ArcPoints];
                _glow[i] = MakeLine($"ShockArcGlow{i}");
                _core[i] = MakeLine($"ShockArcCore{i}");
            }

            GameObject lightHost = new("ShockLight");
            lightHost.transform.SetParent(transform, false);
            _light = lightHost.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = LightColour;
            _light.range = LightRange;
            _light.shadows = LightShadows.None;
            BodyLight.Of(_light).Switch(false);

            _sparks = MakeSparks();
            return _hips != null && _chains.Length > 0;
        }

        private LineRenderer MakeLine(string name)
        {
            GameObject host = new(name);
            host.transform.SetParent(transform, false);
            LineRenderer line = host.AddComponent<LineRenderer>();
            line.sharedMaterial = _material;
            line.useWorldSpace = true;
            // Hidden by having no points: a renderer's enabled flag has its own owners (SS3D0009).
            line.positionCount = 0;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private ParticleSystem MakeSparks()
        {
            GameObject host = new("ShockSparks");
            host.transform.SetParent(transform, false);
            ParticleSystem sparks = host.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = sparks.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1.2f;
            main.maxParticles = 96;
            ParticleSystem.EmissionModule emission = sparks.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = sparks.shape;
            shape.enabled = false;

            ParticleSystemRenderer renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.04f;
            renderer.lengthScale = 1.5f;
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            sparks.Play();
            return sparks;
        }

        private void Hide()
        {
            if (_arcs == null)
            {
                return;
            }

            for (int i = 0; i < ArcCount; i++)
            {
                _arcs[i].Live = false;
                if (_glow[i] != null)
                {
                    _glow[i].positionCount = 0;
                }

                if (_core[i] != null)
                {
                    _core[i].positionCount = 0;
                }
            }

            if (_light != null)
            {
                BodyLight.Of(_light).Switch(false);
            }
        }

        private void Paint(LineRenderer line, float width, Color colour, float alpha)
        {
            line.SetPositions(_points);
            line.widthMultiplier = width;
            colour.a = Mathf.Clamp01(alpha);
            line.startColor = colour;
            line.endColor = colour;
        }

        private float Range(float min, float max) => min + ((float)_random.NextDouble() * (max - min));

        private Vector3 RandomUnit()
        {
            Vector3 v = new(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f));
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.up;
        }
    }
}
