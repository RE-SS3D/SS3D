#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Client: a status lamp on top of an inline or three-way gas device says whether it runs, as /tg/'s pump and filter
    /// sprites do with their "on" and "off" icon states: dark while switched off or unpowered, amber while on with no gas
    /// moving (stalled, no line, nothing to filter), green while it moves gas. The emitter shows its firing state the same
    /// way. The lamp is a small block made at runtime on top of the body, drawn with one of three shared materials copied
    /// from the body's own station material, so it batches (no per-renderer property block, which would take it out of the
    /// GPU Resident Drawer).
    /// </summary>
    public sealed class AtmosRunningGlow
    {
        public enum State
        {
            Off,
            Idle,
            Flowing,
        }

        private const float LampSize = 0.09f;
        private const float LampHeight = 0.025f;

        private static readonly int BaseColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_MainTex");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");

        private static Material[] Materials;

        private readonly MeshRenderer _lamp;

        private AtmosRunningGlow(MeshRenderer lamp) => _lamp = lamp;

        public static State StateOf(bool on, bool flowing) => !on ? State.Off : flowing ? State.Flowing : State.Idle;

        /// <summary>A lamp on <paramref name="device"/>'s body, or a glow that shows nothing when it has no body renderer.</summary>
        public static AtmosRunningGlow Create(GameObject device)
        {
            if (!device.TryGetComponent(out MeshRenderer body) || body.sharedMaterial == null)
                return new AtmosRunningGlow(null);

            Bounds bounds = body.bounds;
            Vector3 top = new(bounds.center.x, bounds.max.y + LampHeight * 0.5f, bounds.center.z);
            return Create(device, device.transform.InverseTransformPoint(top), new Vector3(LampSize, LampHeight, LampSize));
        }

        /// <summary>A lamp of its own place and size, for a fixture with more than one (a disposal unit).</summary>
        public static AtmosRunningGlow Create(GameObject device, Vector3 localPosition, Vector3 size)
        {
            if (!device.TryGetComponent(out MeshRenderer body) || body.sharedMaterial == null)
                return new AtmosRunningGlow(null);

            Materials ??= CreateMaterials(body.sharedMaterial);
            GameObject lamp = new("RunningLamp");
            lamp.transform.SetParent(device.transform, false);
            lamp.transform.localPosition = localPosition;
            lamp.transform.localScale = size;
            lamp.AddComponent<MeshFilter>().sharedMesh = LampMesh();
            MeshRenderer renderer = lamp.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return new AtmosRunningGlow(renderer);
        }

        public void Show(bool on, bool flowing)
        {
            if (_lamp == null)
                return;

            Material wanted = Materials[(int)StateOf(on, flowing)];
            if (_lamp.sharedMaterial != wanted)
                _lamp.sharedMaterial = wanted;
        }

        private static Material[] CreateMaterials(Material source) => new[]
        {
            Lamp(source, new Color(0.08f, 0.08f, 0.09f), Color.black, "Off"),
            Lamp(source, new Color(0.35f, 0.22f, 0.05f), new Color(1.4f, 0.75f, 0.1f), "Idle"),
            Lamp(source, new Color(0.1f, 0.35f, 0.15f), new Color(0.25f, 1.6f, 0.4f), "Flowing"),
        };

        private static Material Lamp(Material source, Color albedo, Color emission, string state)
        {
            Material material = new(source) { name = $"AtmosRunningLamp{state}", enableInstancing = true };
            if (material.HasProperty(BaseMapId))
                material.SetTexture(BaseMapId, Texture2D.whiteTexture);
            if (material.HasProperty(BaseColorId))
                material.SetColor(BaseColorId, albedo);
            if (material.HasProperty(EmissionMapId))
                material.SetTexture(EmissionMapId, Texture2D.whiteTexture);
            if (material.HasProperty(EmissionColorId))
                material.SetColor(EmissionColorId, emission);
            return material;
        }

        private static Mesh Cube;

        private static Mesh LampMesh()
        {
            if (Cube != null)
                return Cube;

            GameObject primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Cube = primitive.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(primitive);
            return Cube;
        }
    }
}
