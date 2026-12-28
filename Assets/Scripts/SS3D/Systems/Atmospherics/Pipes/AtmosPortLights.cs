using SS3D.Systems.Tile.TileMapCreator;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>What a floor vent's or scrubber's lights say of it.</summary>
    public enum PortLightState
    {
        /// <summary>Switched off or without power.</summary>
        Off,

        /// <summary>A vent blowing, or a scrubber on its filters.</summary>
        On,
        Overclocked,
        Broken,
        Wide,
        Siphon,
        SiphonWide,
    }

    /// <summary>
    /// Client: the lights set into a floor vent or scrubber. Each state is a set of shared materials for the light slots of
    /// the body's mesh (<c>StationPortLight.shader</c>, which runs the patterns off the clock), so showing one swaps materials
    /// once and every device in the same state still batches. A look with fewer materials than the mesh has slots leaves its
    /// last slots undrawn, which hides a scrubber's wave disc while nothing pulls across it.
    /// </summary>
    public sealed class AtmosPortLights : MonoBehaviour
    {
        /// <summary>The body's palette is slot 0; its lights follow.</summary>
        private const int FirstLightSlot = 1;

        [Serializable]
        private struct Look
        {
            public PortLightState state;

            [Tooltip("One material per light slot of the mesh, from slot 1: outer, then inner and wave on a scrubber. "
                + "Slots left out at the end aren't drawn.")]
            public Material[] lights;
        }

        private readonly List<Material> _materials = new();

        [SerializeField]
        private MeshRenderer _body;

        [SerializeField]
        private Look[] _looks = Array.Empty<Look>();

        public void Show(PortLightState state)
        {
            if (_body == null)
                return;

            foreach (Look look in _looks)
            {
                if (look.state == state)
                {
                    Show(look.lights);
                    return;
                }
            }
        }

        private void Show(Material[] lights)
        {
            // The map editor may have it dimmed: then this changes what it puts back.
            TileLayerVisibilityService.GetMaterials(_body, _materials);
            bool changed = _materials.Count != FirstLightSlot + lights.Length;
            for (int i = 0; i < lights.Length && !changed; i++)
                changed = _materials[FirstLightSlot + i] != lights[i];

            if (!changed)
                return;

            _materials.RemoveRange(FirstLightSlot, _materials.Count - FirstLightSlot);
            _materials.AddRange(lights);
            TileLayerVisibilityService.SetMaterials(_body, _materials);
        }
    }
}
