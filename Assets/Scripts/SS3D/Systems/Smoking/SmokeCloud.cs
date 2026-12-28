using System;
using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Atmospherics.Visualization;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// All the smoke of one cigar or cigarette on this client (smoking.md §6): the trail off its tip (<see cref="SmokeTrail"/>), the breaths blown
    /// out, and the rings. The room's wind carries it, still air folds it, bodies and thrown things drag it about
    /// (<see cref="SmokeStirrers"/>), and it spreads along a wall it is blown at. It outlives the smoke it came from until the last
    /// of it has thinned away. It steps after <see cref="SmokableVisuals"/> has said where the tip is, with the body posed.
    /// </summary>
    [DefaultExecutionOrder(1001)]
    public sealed class SmokeCloud : MonoBehaviour
    {
        private const int MostPuffs = 320;

        // Smoke just out of the lips passes the smoker's own face.
        private const float ClearOfFaceSeconds = 0.2f;

        // A ring: puffs round it, its size at the lips, and how it opens and travels.
        private const int PuffsARing = 26;
        private const float RingRadius = 0.035f;
        private const float RingOpens = 0.07f;
        private const float RingSpeed = 0.85f;
        private const float RingLife = 3.4f;
        private const float RingHolds = 2.4f;
        private const float RingSeconds = 0.34f;

        /// <summary>A stir this hard, m/s, breaks a ring where it hits it.</summary>
        private const float BreaksRing = 0.25f;

        private static readonly SharedMaterials Shared = new();

        // A look only: never draw on Unity's shared Random, which gameplay rolls use.
        private readonly Random _random = new();
        private readonly SmokeStirrers _stirrers = new();
        private readonly List<Puff> _puffs = new(MostPuffs);
        private readonly List<Breath> _breaths = new();

        private SmokeMesh _mesh;
        private SmokeTrail _trail;
        private Bounds _bounds;
        private float _scale = 1f;
        private Vector3 _tip;
        private bool _left;
        private int _windTurn;
        private float _clock;

        /// <summary>Puffs in the air now (checks).</summary>
        public int PuffCount => _puffs.Count;

        private struct Puff
        {
            public Vector3 At;
            public Vector3 Velocity;
            public Vector3 Wind;
            public Plane Wall;
            public bool HasWall;
            public float Age;
            public float Life;
            public float From;
            public float To;
            public float Alpha;
            public float Seed;

            /// <summary>Seconds it keeps its way, as part of a ring; 0 for loose smoke.</summary>
            public float Holds;
        }

        private sealed class Breath
        {
            public Func<(Vector3 Lips, Vector3 Ahead)?> From;
            public float Strength;
            public bool IsCough;
            public float Seconds;
            public float Age;
            public float Owed;
            public int Rings;
            public float NextRing;
        }

        private sealed class SharedMaterials
        {
            public Material Puffs;
            public Material Trail;
        }

        /// <summary>A cloud for one smoke, <paramref name="scale"/> 1 for a cigarette. Null where nothing is drawn.</summary>
        public static SmokeCloud Create(float scale)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return null;
            }

            Shared.Puffs = Shared.Puffs != null ? Shared.Puffs : MaterialOf("TobaccoSmoke");
            Shared.Trail = Shared.Trail != null ? Shared.Trail : MaterialOf("TobaccoTrail");
            if (Shared.Puffs == null || Shared.Trail == null)
            {
                return null;
            }

            SmokeCloud cloud = new GameObject("SmokeCloud").AddComponent<SmokeCloud>();
            cloud._scale = scale;
            cloud._mesh = new SmokeMesh(MostPuffs);
            cloud._trail = new SmokeTrail(scale);
            Show(cloud.gameObject, cloud._mesh.Mesh, Shared.Puffs);
            GameObject trail = new("Trail");
            trail.transform.SetParent(cloud.transform, false);
            Show(trail, cloud._trail.Mesh, Shared.Trail);
            return cloud;
        }

        /// <summary>Smoke comes off the tip this frame, <paramref name="amount"/> 1 left alone, less while someone pulls it inward.</summary>
        public void Smoulder(Vector3 tip, float amount)
        {
            _tip = tip;
            _trail.Smoulder(tip, amount);
        }

        /// <summary>
        /// A breath out of <paramref name="from"/>, the lips and the way ahead of them, asked again as it goes on; null when they are
        /// gone. <paramref name="strength"/> 0 is a short puff, 1 is full lungs; a strong one blows rings first.
        /// </summary>
        public void Exhale(Func<(Vector3 Lips, Vector3 Ahead)?> from, float strength, bool isCough)
        {
            _breaths.Add(new Breath
            {
                From = from,
                Strength = strength,
                IsCough = isCough,
                Seconds = isCough ? 0.55f : Mathf.Lerp(0.4f, 1.5f, strength),
                Rings = isCough || strength < Smokable.BigBreath ? 0 : strength < 0.7f ? 1 : strength < 0.95f ? 2 : 3,
            });
        }

        /// <summary>Nothing more comes: the cloud goes once it has thinned away.</summary>
        public void Leave() => _left = true;

        /// <summary>One step. The cloud runs it each frame; a check that has no frames calls it itself.</summary>
        public void Step(float deltaTime)
        {
            deltaTime = Mathf.Min(deltaTime, 0.05f);
            _clock += deltaTime;
            _stirrers.Follow(_bounds, deltaTime);
            for (int i = _breaths.Count - 1; i >= 0; i--)
            {
                if (!Blow(_breaths[i], deltaTime))
                {
                    _breaths.RemoveAt(i);
                }
            }

            _windTurn = (_windTurn + 1) % 8;
            StepPuffs(deltaTime);
            _trail.Step(deltaTime, _clock, _stirrers);
            Draw();
        }

        private void LateUpdate()
        {
            Step(Time.deltaTime);
            if (_left && _puffs.Count == 0 && _trail.IsGone && _breaths.Count == 0)
            {
                gameObject.Dispose(true);
            }
        }

        private void OnDestroy()
        {
            if (_mesh != null)
            {
                DestroyImmediate(_mesh.Mesh);
                DestroyImmediate(_trail.Mesh);
            }
        }

        private static Material MaterialOf(string shaderName)
        {
            Shader shader = Resources.Load<Shader>("Smoking/" + shaderName);
            return shader != null && shader.isSupported ? new Material(shader) { name = shaderName, hideFlags = HideFlags.HideAndDontSave } : null;
        }

        private static void Show(GameObject on, Mesh mesh, Material material)
        {
            on.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = on.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private bool Blow(Breath breath, float deltaTime)
        {
            if (breath.From() is not { } mouth)
            {
                return false;
            }

            Vector3 ahead = Vector3.ProjectOnPlane(mouth.Ahead, Vector3.up).normalized;
            if (breath.Rings > 0)
            {
                // Chin up for the rings, so they rise as they go and are seen from above.
                breath.NextRing -= deltaTime;
                if (breath.NextRing <= 0f)
                {
                    breath.Rings--;
                    breath.NextRing = RingSeconds;
                    BlowRing(mouth.Lips, ((ahead * 0.8f) + (Vector3.up * 0.6f)).normalized);
                }

                return true;
            }

            breath.Age += deltaTime;
            float share = Mathf.Clamp01(breath.Age / breath.Seconds);

            // A cough comes in three jerks; a breath swells and tails off.
            float force = breath.IsCough ? (Mathf.Repeat(share * 3f, 1f) < 0.45f ? 1f : 0f) : Mathf.Sin(Mathf.PI * Mathf.Pow(share, 0.6f));
            breath.Owed += deltaTime * force * Mathf.Lerp(34f, 46f, breath.Strength);
            Plane wall = default;
            bool hasWall = breath.Owed >= 1f && TryFindWall(mouth.Lips, ahead, out wall);
            for (; breath.Owed >= 1f; breath.Owed--)
            {
                float spread = breath.IsCough ? 0.45f : 0.17f;
                Vector3 way = (ahead + (Vector3.down * 0.12f) + (Scatter() * spread)).normalized;
                Add(new Puff
                {
                    At = mouth.Lips + (Scatter() * 0.008f),
                    Velocity = way * (Mathf.Lerp(1.2f, 2.5f, breath.Strength) * Between(0.6f, 1.15f) * (0.5f + (0.5f * force))),
                    Wall = wall,
                    HasWall = hasWall,
                    Life = Between(0.8f, 1.2f) * Mathf.Lerp(1.7f, 3.8f, breath.Strength),
                    From = 0.022f,
                    To = Between(0.8f, 1.2f) * Mathf.Lerp(0.1f, 0.19f, breath.Strength) * _scale,
                    Alpha = Mathf.Lerp(0.3f, 0.42f, breath.Strength),
                    Seed = Between(0f, 1f),
                });
            }

            return breath.Age < breath.Seconds;
        }

        private void BlowRing(Vector3 lips, Vector3 way)
        {
            Vector3 across = Vector3.Cross(way, Vector3.up).normalized;
            Vector3 over = Vector3.Cross(across, way);
            bool hasWall = TryFindWall(lips, way, out Plane wall);
            for (int i = 0; i < PuffsARing; i++)
            {
                float angle = i / (float)PuffsARing * Mathf.PI * 2f;
                Vector3 round = (across * Mathf.Cos(angle)) + (over * Mathf.Sin(angle));
                Add(new Puff
                {
                    At = lips + (way * 0.02f) + (round * RingRadius),
                    Velocity = (way * RingSpeed) + (round * RingOpens),
                    Wall = wall,
                    HasWall = hasWall,
                    Life = RingLife * Between(0.92f, 1.08f),
                    From = 0.02f,
                    To = 0.05f * _scale,
                    Alpha = 0.42f,
                    Seed = Between(0f, 1f),
                    Holds = RingHolds,
                });
            }
        }

        private void Add(Puff puff)
        {
            if (_puffs.Count >= MostPuffs)
            {
                _puffs.RemoveAt(0);
            }

            _puffs.Add(puff);
        }

        private void StepPuffs(float deltaTime)
        {
            for (int i = _puffs.Count - 1; i >= 0; i--)
            {
                Puff puff = _puffs[i];
                puff.Age += deltaTime;
                if (puff.Age >= puff.Life)
                {
                    _puffs.RemoveAt(i);
                    continue;
                }

                if (i % 8 == _windTurn)
                {
                    AtmosAtlasWind.TrySampleAt(puff.At, out puff.Wind);
                }

                // A ring keeps its way until its time is up or something breaks it, and only then drifts with the air.
                float loose = puff.Holds <= 0f ? 1f : Mathf.InverseLerp(puff.Holds * 0.55f, puff.Holds, puff.Age);
                Vector3 air = puff.Wind + (SmokeAir.Eddy(puff.At, _clock) * (0.26f * Mathf.Min(1f, puff.Age))) + (Vector3.up * 0.07f);
                puff.Velocity = Vector3.Lerp(puff.Velocity, air, 1f - Mathf.Exp(-Mathf.Lerp(0.22f, 2.3f, loose) * deltaTime));
                if (puff.Wind.sqrMagnitude > 0.25f)
                {
                    puff.Holds = 0f;
                }

                Vector3 before = puff.At;
                puff.At += puff.Velocity * deltaTime;
                if (puff.Age > ClearOfFaceSeconds && _stirrers.Stir(before, ref puff.At, ref puff.Velocity, deltaTime) > BreaksRing)
                {
                    puff.Holds = 0f;
                }

                if (puff.HasWall && puff.Wall.GetDistanceToPoint(puff.At) < 0.03f)
                {
                    // It spreads along the wall as it hits it.
                    Vector3 off = puff.Wall.normal;
                    float into = Mathf.Max(0f, -Vector3.Dot(puff.Velocity, off));
                    puff.Velocity += off * into;
                    puff.Velocity += Vector3.ProjectOnPlane(Scatter(), off) * (into * 0.8f);
                    puff.At = before + (puff.Velocity * deltaTime);
                    puff.Holds = 0f;
                }

                _puffs[i] = puff;
            }
        }

        private void Draw()
        {
            _mesh.Begin();
            Bounds bounds = new(_puffs.Count > 0 ? _puffs[0].At : _tip, Vector3.one * 0.1f);
            foreach (Puff puff in _puffs)
            {
                float share = puff.Age / puff.Life;
                float radius = Mathf.Lerp(puff.From, puff.To, 1f - Mathf.Pow(1f - share, puff.Holds > 0f ? 1.2f : 2.2f));

                // The same smoke spread wider is thinner.
                float spread = puff.Holds > 0f ? 1f : Mathf.Pow(puff.From / radius, 0.45f);
                float alpha = puff.Alpha * spread * Mathf.Clamp01(puff.Age / 0.08f) * Mathf.Pow(1f - share, 0.9f);
                _mesh.AddPuff(puff.At, radius, alpha, puff.Seed, puff.Holds > 0f ? share * 0.6f : share);
                bounds.Encapsulate(puff.At);
            }

            _trail.Draw(ref bounds);
            bounds.Expand(0.5f);
            _bounds = bounds;
            _mesh.End(bounds);
        }

        private static bool TryFindWall(Vector3 lips, Vector3 ahead, out Plane wall)
        {
            wall = default;
            if (!Physics.Raycast(lips, ahead, out RaycastHit hit, 2.5f, LayerMask.GetMask("Walls"), QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            wall = new Plane(hit.normal, hit.point);
            return true;
        }

        private float Between(float from, float to) => Mathf.Lerp(from, to, (float)_random.NextDouble());

        private Vector3 Scatter() => new(Between(-1f, 1f), Between(-1f, 1f), Between(-1f, 1f));
    }
}
