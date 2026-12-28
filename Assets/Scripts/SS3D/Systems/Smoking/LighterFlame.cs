using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// The flame on a lighter's wick: a small solid fire (<c>LighterFlame.shader</c>) that always stands upright, licks and wavers,
    /// and is blown back by the air it moves through. Presentation only.
    /// </summary>
    internal sealed class LighterFlame
    {
        /// <summary>The box the shader draws in, in the flame's radii and length: room for its tip blown aside.</summary>
        private const float BoxReach = 4.6f;
        private const float BoxTop = 1.08f;

        /// <summary>How far the tip can be blown aside, in radii.</summary>
        private const float MostLean = 2.5f;

        /// <summary>Radii the tip goes aside in air moving at 1 m/s, and how quickly it follows, a second.</summary>
        private const float LeanPerSpeed = 0.9f;
        private const float LeanFollow = 9f;

        /// <summary>Faster than this was no movement but a jump (a teleport, another hand), m/s.</summary>
        private const float Jumped = 25f;

        private static readonly int LeanId = Shader.PropertyToID("_Lean");
        private static readonly int ClockId = Shader.PropertyToID("_Clock");
        private static readonly SharedAssets Shared = new();

        private readonly Transform _transform;
        private readonly MeshRenderer _renderer;
        private readonly MaterialPropertyBlock _block = new();
        private Vector3 _lean;
        private Vector3 _last;
        private bool _burnt;

        public LighterFlame(Transform wick)
        {
            GameObject flame = new("LighterFlame");
            _transform = flame.transform;
            _transform.SetParent(wick, false);
            flame.AddComponent<MeshFilter>().sharedMesh = Box();
            _renderer = flame.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = Paint();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>Out: the next one starts straight up.</summary>
        public void Hide()
        {
            _burnt = false;
            _transform.gameObject.SetActive(false);
        }

        /// <summary>
        /// Burns this frame at <paramref name="wick"/>, <paramref name="length"/> and <paramref name="radius"/> in metres, in a
        /// <paramref name="wind"/>. <paramref name="clock"/> runs its licks.
        /// </summary>
        public void Burn(Vector3 wick, float length, float radius, Vector3 wind, float clock, float deltaTime)
        {
            Vector3 moved = _burnt && deltaTime > 0f ? (wick - _last) / deltaTime : Vector3.zero;
            _last = wick;
            Vector3 air = moved.sqrMagnitude < Jumped * Jumped ? wind - moved : wind;
            Vector3 lean = Vector3.ClampMagnitude(new Vector3(air.x, 0f, air.z) * LeanPerSpeed, MostLean);
            _lean = _burnt ? Vector3.Lerp(_lean, lean, 1f - Mathf.Exp(-LeanFollow * deltaTime)) : Vector3.zero;
            _burnt = true;

            _transform.gameObject.SetActive(true);
            _transform.SetPositionAndRotation(wick, Quaternion.identity);
            _transform.localScale = new Vector3(radius, length, radius);
            _block.SetVector(LeanId, _lean);
            _block.SetFloat(ClockId, clock);
            _renderer.SetPropertyBlock(_block);
        }

        private static Material Paint()
        {
            if (Shared.Material == null)
            {
                Shader shader = Resources.Load<Shader>("Smoking/LighterFlame");
                if (shader != null)
                {
                    Shared.Material = new Material(shader) { name = "LighterFlame", hideFlags = HideFlags.HideAndDontSave };
                }
            }

            return Shared.Material;
        }

        private static Mesh Box()
        {
            if (Shared.Mesh != null)
            {
                return Shared.Mesh;
            }

            Vector3[] corners = new Vector3[8];
            for (int i = 0; i < corners.Length; i++)
            {
                corners[i] = new Vector3((i & 1) == 0 ? -BoxReach : BoxReach, (i & 2) == 0 ? 0f : BoxTop, (i & 4) == 0 ? -BoxReach : BoxReach);
            }

            Shared.Mesh = new Mesh
            {
                name = "LighterFlame",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = corners,
                triangles = new[]
                {
                    0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5,
                },
            };
            Shared.Mesh.RecalculateBounds();
            return Shared.Mesh;
        }

        private sealed class SharedAssets
        {
            public Material Material;
            public Mesh Mesh;
        }
    }
}
