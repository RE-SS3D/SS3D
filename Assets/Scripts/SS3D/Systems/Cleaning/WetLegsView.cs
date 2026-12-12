using System.Collections.Generic;
using SS3D.Systems.Liquids;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Client: a body that wades through floor liquid is wet up to how deep it went, and dries off over
    /// <see cref="DryIn"/> once it is out, through the station shader (<c>StationSoles.hlsl</c>, <c>_SS3DWet</c>). What is
    /// under the wet line, skin and clothes alike, is darker, and takes the colour of an opaque liquid (blood, oil); water
    /// only darkens. Each client reads its own floor liquid, so nothing is sent. A dry body costs a level lookup a frame.
    /// </summary>
    internal sealed class WetLegsView
    {
        /// <summary>Seconds wet legs take to dry once out of the liquid.</summary>
        public const float DryIn = 20f;

        private static readonly int WetId = Shader.PropertyToID("_SS3DWet");
        private static readonly int ColourId = Shader.PropertyToID("_SS3DWetColour");

        // Metres of level a body wades in from (as FloorLiquidStir stirs), and how far over it the wading splashes it.
        private const float WadeFrom = 0.02f;
        private const float Splash = 0.05f;

        // How much of an opaque liquid's colour shows on what it soaked: a clear one only darkens.
        private const float MostTint = 0.7f;

        // Changes smaller than these aren't sent to the renderers: drying sends about twice a second.
        private const float LineStep = 0.005f;
        private const float WetStep = 0.025f;

        private readonly Transform _root;
        private readonly Renderer[] _renderers;
        private readonly List<Material> _materials = new();
        private readonly MaterialPropertyBlock _block = new();

        // Metres up from the body's root it is wet to, how wet it still is, and the colour it takes.
        private float _height;
        private float _wetness;
        private Vector4 _colour;
        private Vector2 _sent;

        public WetLegsView(Transform root)
        {
            _root = root;
            _renderers = root.GetComponentsInChildren<Renderer>(true);
        }

        public void Draw(float deltaTime)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            Vector3 at = _root.position;
            float level = catalog != null ? FloorLiquidView.LevelAt(at, catalog) : 0f;
            if (level >= WadeFrom)
            {
                _height = Mathf.Max(_wetness > 0f ? _height : 0f, level + Splash);
                _wetness = 1f;
                Soak(at);
            }
            else if (_wetness > 0f)
            {
                _wetness = Mathf.Max(_wetness - deltaTime / DryIn, 0f);
            }

            float line = at.y + _height;
            bool isDry = _wetness <= 0f;
            if (isDry ? _sent.y <= 0f : Mathf.Abs(line - _sent.x) < LineStep && Mathf.Abs(_wetness - _sent.y) < WetStep)
            {
                return;
            }

            _sent = new Vector2(line, _wetness);
            Send(new Vector4(line, _wetness, 0f, 0f));
        }

        // Takes on the colour of what it wades in, an opaque liquid's more than a clear one's.
        private void Soak(Vector3 at)
        {
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (kinds == null || !FloorLiquidView.TryGetAt(at, out FloorLiquidMix mix, out _))
            {
                return;
            }

            FloorLiquidLook look = FloorLiquidLook.Of(kinds, mix, 0f);
            float4 colour = math.lerp(look.Deep, look.Thin, 0.5f);
            float tint = Mathf.SmoothStep(0f, MostTint, Mathf.InverseLerp(0.6f, 1f, look.Deep.w));
            _colour = new Vector4(colour.x, colour.y, colour.z, tint);
        }

        // Per material slot, read first: skin tint, soot and sole dirt are in the same blocks.
        private void Send(Vector4 wet)
        {
            foreach (Renderer renderer in _renderers)
            {
                if (renderer == null)
                {
                    continue;
                }

                renderer.GetSharedMaterials(_materials);
                for (int slot = 0; slot < _materials.Count; slot++)
                {
                    renderer.GetPropertyBlock(_block, slot);
                    _block.SetVector(WetId, wet);
                    _block.SetVector(ColourId, _colour);
                    renderer.SetPropertyBlock(_block, slot);
                }
            }
        }
    }
}
