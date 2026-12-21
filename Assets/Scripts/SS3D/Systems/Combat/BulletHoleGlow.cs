#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra;
using SS3D.Systems.Combat.Interactions;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A bullet hole that is still hot: it glows in the shape of the hole, cools from a pale orange to a dull red and is gone,
    /// leaving the cold hole it lies over. On a flat hole it is a box over the decal; on a dented one it is a second material on
    /// the dent's mesh (<see cref="BulletHoleDent"/>). It is under the hole's decal, so it goes when that is trimmed or cleared.
    /// It cools by the clock, not by the frames it ran: a hole switched off for a while (on a door leaf in the wall, DoorwayClip)
    /// comes back as cool as it would have been.
    /// </summary>
    public sealed class BulletHoleGlow : MonoBehaviour
    {
        private const string ShaderPath = "Combat/BulletHoleGlow";

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int HeatId = Shader.PropertyToID("_Heat");
        private static Material SharedMaterial;
        private static Mesh Box;

        private MeshRenderer _renderer;
        private MaterialPropertyBlock _block;
        private float _coolSeconds;
        private float _hotAt;
        /// <summary>The renderer's materials once cold, or null for a glow that is its own object and goes.</summary>
        private Material[] _whenCold;

        /// <summary>
        /// Lays a glow over <paramref name="decal"/>, a hole <paramref name="size"/> metres across whose box runs
        /// <paramref name="depth"/> metres into the surface from the decal. <paramref name="mask"/> is the hole's own shape.
        /// </summary>
        public static void Attach(Transform decal, Texture mask, float size, float depth, ShotEffects look)
        {
            if (SharedMaterial == null)
            {
                Shader shader = Resources.Load<Shader>(ShaderPath);
                if (shader == null)
                {
                    return;
                }

                SharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            if (Box == null)
            {
                Box = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            }

            // A box that paints the surface inside it, found from the depth texture: a wall's visible face sits behind its
            // collider, so a flat card at the hit would float or be buried.
            GameObject host = new("HotGlow");
            host.transform.SetParent(decal, false);
            host.transform.localPosition = new Vector3(0f, 0f, depth * 0.5f);
            host.transform.localScale = new Vector3(size, size, depth);
            host.AddComponent<MeshFilter>().sharedMesh = Box;
            MeshRenderer renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = SharedMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            MaterialPropertyBlock block = new();
            if (mask != null)
            {
                block.SetTexture(MainTexId, mask);
            }

            block.SetColor(ColorId, look.HotColor);
            Drive(renderer, block, look.CoolSeconds, null);
        }

        /// <summary>
        /// Cools the heat in <paramref name="block"/> of <paramref name="renderer"/> over <paramref name="coolSeconds"/>, then
        /// leaves it with <paramref name="whenCold"/>, or removes its object when that is null.
        /// </summary>
        internal static void Drive(MeshRenderer renderer, MaterialPropertyBlock block, float coolSeconds, Material[] whenCold)
        {
            BulletHoleGlow glow = renderer.gameObject.AddComponent<BulletHoleGlow>();
            glow._renderer = renderer;
            glow._block = block;
            glow._coolSeconds = Mathf.Max(coolSeconds, 0.01f);
            glow._hotAt = Time.time;
            glow._whenCold = whenCold;
            glow.Apply(1f);
        }

        private void Update()
        {
            float left = 1f - ((Time.time - _hotAt) / _coolSeconds);
            if (left <= 0f)
            {
                if (_whenCold == null)
                {
                    gameObject.Dispose(true);
                }
                else
                {
                    _renderer.sharedMaterials = _whenCold;
                    enabled = false;
                }

                return;
            }

            // Loses heat fastest while hottest.
            Apply(left * Mathf.Sqrt(left));
        }

        private void Apply(float heat)
        {
            _block.SetFloat(HeatId, heat);
            _renderer.SetPropertyBlock(_block);
        }
    }
}
