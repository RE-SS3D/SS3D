using System;
using Coimbra;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>
    /// What a cloud of gas looks like: a cluster of see-through puffs in the gas's colour, about two units wide, so a parent
    /// scaled to <see cref="MapEditorGases.CloudRadius"/> draws a cloud that size. The ghost a click places and the placed
    /// clouds share it. The session owns it (<see cref="MapEditorGasSession.Shape"/>), and its material goes with the session.
    /// </summary>
    internal sealed class MapEditorGasCloudShape : IDisposable
    {
        /// <summary>A floating cloud's opacity, and one that was let go (drawn only on the Gases tab).</summary>
        public const float FloatingAlpha = 0.42f;
        public const float ReleasedAlpha = 0.14f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        // Each puff's middle and width, in cloud radii.
        private static readonly (Vector3 Offset, float Width)[] Puffs =
        {
            (new Vector3(0f, 0f, 0f), 1.3f),
            (new Vector3(0.6f, -0.15f, 0.15f), 0.95f),
            (new Vector3(-0.6f, -0.1f, -0.1f), 1f),
            (new Vector3(0.1f, -0.1f, 0.6f), 0.9f),
            (new Vector3(-0.15f, -0.15f, -0.6f), 0.85f),
            (new Vector3(0.05f, 0.45f, 0f), 0.9f),
        };

        private Mesh _sphere;
        private Material _material;
        private MaterialPropertyBlock _properties;

        /// <summary>Puffs under <paramref name="parent"/>, in <paramref name="color"/> at its own alpha.</summary>
        public MeshRenderer[] Build(Transform parent, Color color)
        {
            MeshRenderer[] renderers = new MeshRenderer[Puffs.Length];
            for (int i = 0; i < Puffs.Length; i++)
            {
                GameObject puff = new("Puff");
                puff.transform.SetParent(parent, false);
                puff.transform.localPosition = Puffs[i].Offset;
                puff.transform.localScale = Vector3.one * Puffs[i].Width;
                puff.AddComponent<MeshFilter>().sharedMesh = GetSphere();
                MeshRenderer renderer = puff.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = GetMaterial();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderers[i] = renderer;
            }

            Tint(renderers, color);
            return renderers;
        }

        public void Tint(MeshRenderer[] renderers, Color color)
        {
            _properties ??= new MaterialPropertyBlock();
            _properties.SetColor(BaseColorId, color);
            foreach (MeshRenderer renderer in renderers)
            {
                if (renderer != null)
                    renderer.SetPropertyBlock(_properties);
            }
        }

        /// <summary>A gas's colour at <paramref name="alpha"/>, lifted a little so a dark gas still reads over a dark floor.</summary>
        public static Color Shade(Color gas, float alpha)
        {
            Color shade = Color.Lerp(gas, Color.white, 0.2f);
            shade.a = alpha;
            return shade;
        }

        /// <summary>The material goes. The sphere is Unity's own mesh, so it stays.</summary>
        public void Dispose()
        {
            if (_material != null)
                CoreUtils.Destroy(_material);

            _material = null;
        }

        private Mesh GetSphere()
        {
            if (_sphere == null)
            {
                GameObject primitive = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _sphere = primitive.GetComponent<MeshFilter>().sharedMesh;
                primitive.Dispose(true);
            }

            return _sphere;
        }

        // URP's Unlit, see-through and not writing depth, so puffs blend over each other and over the floor.
        private Material GetMaterial()
        {
            if (_material != null)
                return _material;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");

            _material = new Material(shader) { name = "MapEditorGasCloud", hideFlags = HideFlags.HideAndDontSave };
            _material.SetFloat("_Surface", 1f);
            _material.SetFloat("_Blend", 0f);
            _material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _material.SetFloat("_ZWrite", 0f);
            _material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _material.renderQueue = (int)RenderQueue.Transparent;
            return _material;
        }
    }
}
