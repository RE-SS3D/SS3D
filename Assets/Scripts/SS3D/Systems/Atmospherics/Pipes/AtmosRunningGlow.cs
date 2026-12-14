using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Client: a status lamp on top of an inline or three-way gas device says whether it runs, as /tg/'s pump and filter
    /// sprites do with their "on" and "off" icon states: dark while switched off or unpowered, amber while on with no gas
    /// moving (stalled, no line, nothing to filter), green while it moves gas. Art with a status strip (the pumps, filters
    /// and mixers, the freezer and heater, and the emitter, which shows its own firing state through it) carries it as a
    /// submesh drawn with <see cref="StatusLampMaterialPrefix"/>'s material; the lamp recolours that slot. Art without one
    /// gets a small block made at runtime on top of the body. Either
    /// way it draws with one of three shared materials copied from the body's own station material, so it batches (no
    /// per-renderer property block, which would take it out of the GPU Resident Drawer).
    /// </summary>
    public sealed class AtmosRunningGlow
    {
        public enum State
        {
            Off,
            Idle,
            Flowing,
        }

        /// <summary>Names the material a model's status-strip submesh is imported with (<c>AtmosStatusLamp.mat</c>).</summary>
        public const string StatusLampMaterialPrefix = "AtmosStatusLamp";

        private const float LampSize = 0.09f;
        private const float LampHeight = 0.025f;

        private static readonly int BaseColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_MainTex");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");

        private static Material[] Materials;

        private readonly MeshRenderer _lamp;

        // The lamp's slot in _lamp's materials: the status strip's on the body, or 0 on a runtime block.
        private readonly int _slot;

        private AtmosRunningGlow(MeshRenderer lamp, int slot)
        {
            _lamp = lamp;
            _slot = slot;
        }

        public static State StateOf(bool on, bool flowing) => !on ? State.Off : flowing ? State.Flowing : State.Idle;

        /// <summary>A lamp on <paramref name="device"/>'s body, or a glow that shows nothing when it has no body renderer.</summary>
        public static AtmosRunningGlow Create(GameObject device)
        {
            if (!device.TryGetComponent(out MeshRenderer body) || body.sharedMaterial == null)
                return new AtmosRunningGlow(null, 0);

            Materials ??= CreateMaterials(body.sharedMaterial);
            Material[] slots = body.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null && slots[i].name.StartsWith(StatusLampMaterialPrefix, System.StringComparison.Ordinal))
                    return new AtmosRunningGlow(body, i);
            }

            Bounds bounds = body.bounds;
            GameObject lamp = new("RunningLamp");
            lamp.transform.SetParent(device.transform, false);
            lamp.transform.position = new Vector3(bounds.center.x, bounds.max.y + LampHeight * 0.5f, bounds.center.z);
            lamp.transform.localScale = new Vector3(LampSize, LampHeight, LampSize);
            lamp.AddComponent<MeshFilter>().sharedMesh = LampMesh();
            MeshRenderer renderer = lamp.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return new AtmosRunningGlow(renderer, 0);
        }

        public void Show(bool on, bool flowing)
        {
            if (_lamp == null)
                return;

            Material[] slots = _lamp.sharedMaterials;
            Material wanted = Materials[(int)StateOf(on, flowing)];
            if (slots[_slot] == wanted)
                return;

            slots[_slot] = wanted;
            _lamp.sharedMaterials = slots;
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
