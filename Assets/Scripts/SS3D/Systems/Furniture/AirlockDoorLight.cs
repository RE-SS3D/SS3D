using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Paints an airlock's door light, for <see cref="AirLockOpener.SetDoorLightColor"/>: tints the light's material slot
    /// on each renderer through a property block (no material copies), and on a skinned door with an indicator panel sets
    /// its blend shapes 1 and 2 (green while opening, red while closing, both off otherwise). A panel of its own, with no
    /// bones, is a plain mesh while both are off (<see cref="RestingSkin"/>). Presentation only.
    /// </summary>
    public sealed class AirlockDoorLight
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly IReadOnlyList<Renderer> _renderers;
        private readonly IReadOnlyList<SkinnedMeshRenderer> _skinned;
        private readonly List<RestingSkin> _panels = new();
        private readonly int _materialIndex;
        private readonly List<Material> _sharedMaterialsScratch = new(4);
        private MaterialPropertyBlock _block;
        private int _colorPropertyId;
        private bool _resolved;
        private bool _hasSlot;

        public AirlockDoorLight(IReadOnlyList<Renderer> renderers, IReadOnlyList<SkinnedMeshRenderer> skinned, int materialIndex)
        {
            _renderers = renderers;
            _skinned = skinned;
            _materialIndex = materialIndex;
            for (int i = 0; skinned != null && i < skinned.Count; i++)
            {
                // A door in one skinned mesh moves with its bones, whatever its light does.
                if (skinned[i] == null || skinned[i].bones.Length > 0 || RestingSkin.For(skinned[i]) is not { } panel)
                {
                    continue;
                }

                panel.Rest();
                _panels.Add(panel);
            }
        }

        public void Paint(Color color)
        {
            if (_renderers != null)
            {
                Resolve();
                if (_hasSlot && _colorPropertyId != 0)
                {
                    _block ??= new MaterialPropertyBlock();
                    for (int i = 0; i < _renderers.Count; i++)
                    {
                        Renderer renderer = _renderers[i];
                        if (renderer == null)
                        {
                            continue;
                        }

                        renderer.GetPropertyBlock(_block, _materialIndex);
                        _block.SetColor(_colorPropertyId, color);
                        renderer.SetPropertyBlock(_block, _materialIndex);
                    }
                }
            }

            if (_skinned == null)
            {
                return;
            }

            float opening = color == AirLockOpener.DoorLightOpeningColor ? 100f : 0f;
            float closing = color == AirLockOpener.DoorLightClosingColor ? 100f : 0f;
            for (int i = 0; i < _skinned.Count; i++)
            {
                SkinnedMeshRenderer skinnedRenderer = _skinned[i];
                if (skinnedRenderer == null)
                {
                    continue;
                }

                skinnedRenderer.SetBlendShapeWeight(1, opening);
                skinnedRenderer.SetBlendShapeWeight(2, closing);
            }

            foreach (RestingSkin panel in _panels)
            {
                if (opening > 0f || closing > 0f)
                {
                    panel.Move();
                }
                else
                {
                    panel.Rest();
                }
            }
        }

        /// <summary>Finds the colour property on the light slot's material, once (reading sharedMaterials allocates).</summary>
        private void Resolve()
        {
            if (_resolved)
            {
                return;
            }

            _resolved = true;
            for (int i = 0; i < _renderers.Count; i++)
            {
                Renderer renderer = _renderers[i];
                if (renderer == null)
                {
                    continue;
                }

                _sharedMaterialsScratch.Clear();
                renderer.GetSharedMaterials(_sharedMaterialsScratch);
                if (_materialIndex >= _sharedMaterialsScratch.Count)
                {
                    continue;
                }

                Material material = _sharedMaterialsScratch[_materialIndex];
                if (material == null)
                {
                    continue;
                }

                if (material.HasProperty(BaseColorId))
                {
                    _hasSlot = true;
                    _colorPropertyId = BaseColorId;
                    return;
                }

                if (material.HasProperty(ColorId))
                {
                    _hasSlot = true;
                    _colorPropertyId = ColorId;
                    return;
                }
            }
        }
    }
}
