#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.FloorVisuals
{
    /// <summary>
    /// Loads <see cref="FloorDecalDefinition"/> assets from Resources/FloorVisuals/Decals.
    /// </summary>
    [ProjectSettings("SS3D/Assets", "Floor Decal Catalog")]
    public sealed class FloorDecalCatalog : ScriptableSettings
    {
        [SerializeField]
        private List<FloorDecalDefinition> _definitions = new();

        /// <summary>
        /// Runtime view: the serialized list plus Resources and the placeholder. Never written back to
        /// <see cref="_definitions"/>, which would save Play Mode objects into the settings asset.
        /// </summary>
        private List<FloorDecalDefinition> _all;
        private Dictionary<ushort, FloorDecalDefinition> _byId;
        private static FloorDecalCatalog RuntimeFallback;

        public IReadOnlyList<FloorDecalDefinition> Definitions
        {
            get
            {
                EnsureIndex();
                return _all;
            }
        }

        public static FloorDecalCatalog Get()
        {
            FloorDecalCatalog catalog = ScriptableSettings.GetOrFind<FloorDecalCatalog>();
            if (catalog != null)
                return catalog;

            if (RuntimeFallback == null)
            {
                RuntimeFallback = CreateInstance<FloorDecalCatalog>();
                RuntimeFallback.hideFlags = HideFlags.HideAndDontSave;
            }

            return RuntimeFallback;
        }

        public bool TryGet(ushort id, out FloorDecalDefinition definition)
        {
            EnsureIndex();
            return _byId.TryGetValue(id, out definition);
        }

        public void RebuildIndex()
        {
            _byId = null;
            EnsureIndex();
        }

        private void EnsureIndex()
        {
            if (_byId != null)
                return;

            _byId = new Dictionary<ushort, FloorDecalDefinition>();
            _all = new List<FloorDecalDefinition>();
            foreach (FloorDecalDefinition definition in _definitions ?? new List<FloorDecalDefinition>())
            {
                if (definition != null && !_all.Contains(definition))
                    _all.Add(definition);

                if (definition == null || definition.Id == 0)
                    continue;

                _byId[definition.Id] = definition;
            }

            FloorDecalDefinition[] resources = Resources.LoadAll<FloorDecalDefinition>("FloorVisuals/Decals");
            foreach (FloorDecalDefinition definition in resources)
            {
                if (definition == null || definition.Id == 0)
                    continue;

                _byId[definition.Id] = definition;
                if (!_all.Contains(definition))
                    _all.Add(definition);
            }

            // No stand-in when there are none: floor paint took over from the old department-corner decal, and the map
            // editor hides its Decals sub-tab while it is empty.
        }
    }
}
