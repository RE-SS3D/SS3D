using Coimbra;
using SS3D.Systems.Combat.Interactions;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A bullet hole that is still hot: it glows in the shape of the hole, cools from a pale orange to a dull red and is gone,
    /// leaving the black decal it lies over. It is a child of that decal, so it goes when the decal is trimmed or cleared.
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
        private float _elapsed;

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
                Box = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            }

            GameObject host = new("HotGlow");
            host.transform.SetParent(decal, false);
            host.transform.localPosition = new Vector3(0f, 0f, depth * 0.5f);
            host.transform.localScale = new Vector3(size, size, depth);
            host.AddComponent<MeshFilter>().sharedMesh = Box;
            MeshRenderer renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = SharedMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            BulletHoleGlow glow = host.AddComponent<BulletHoleGlow>();
            glow._renderer = renderer;
            glow._coolSeconds = look.CoolSeconds;
            glow._block = new MaterialPropertyBlock();
            if (mask != null)
            {
                glow._block.SetTexture(MainTexId, mask);
            }

            glow._block.SetColor(ColorId, look.HotColor);
            glow.Apply(1f);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float left = 1f - (_elapsed / _coolSeconds);
            if (left <= 0f)
            {
                gameObject.Dispose(true);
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
