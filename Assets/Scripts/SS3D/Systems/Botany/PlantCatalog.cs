using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// Every crop, in Resources. A crop's id is its place in the list plus one, the same on server and client, so add new
    /// ones at the end.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(PlantCatalog), menuName = "SS3D/Botany/Plant Catalog")]
    public sealed class PlantCatalog : ScriptableObject, IPlantSpecies
    {
        [ProcessScoped("a cache of an asset")]
        private static PlantCatalog _instance;

        [SerializeField] private PlantSpecies[] _species = Array.Empty<PlantSpecies>();

        [Tooltip("The item a cut graft is.")]
        [SerializeField] private ObjectAssetReference _graft;

        [NonSerialized] private Dictionary<PlantSpecies, ushort> _ids;
        [NonSerialized] private ReagentRegistry _registry;
        [NonSerialized] private ReagentGene[][] _reagents;
        [NonSerialized] private ushort[][] _mutations;
        [NonSerialized] private ushort[] _wild;
        [NonSerialized] private TrayChemistry _chemistry;

        public static PlantCatalog Instance =>
            _instance != null ? _instance : _instance = Resources.Load<PlantCatalog>(nameof(PlantCatalog));

        public IReadOnlyList<PlantSpecies> Species => _species;

        public ObjectAssetReference Graft => _graft;

        /// <summary>What the reagents do in a tray, or null before the substances are up.</summary>
        public TrayChemistry Chemistry => Resolve(SubstancesSubSystem.CurrentRegistry) ? _chemistry : null;

        public PlantSpecies Get(ushort id) => id > 0 && id <= _species.Length ? _species[id - 1] : null;

        public ushort IdOf(PlantSpecies species)
        {
            if (species == null)
            {
                return 0;
            }

            if (_ids == null || _ids.Count != _species.Length)
            {
                _ids = new Dictionary<PlantSpecies, ushort>();
                for (int i = 0; i < _species.Length; i++)
                {
                    _ids[_species[i]] = (ushort)(i + 1);
                }
            }

            return _ids.TryGetValue(species, out ushort id) ? id : (ushort)0;
        }

        /// <inheritdoc/>
        public SeedGenome NewSeed(ushort species)
        {
            PlantSpecies crop = Get(species);
            if (crop == null)
            {
                return default;
            }

            Resolve(SubstancesSubSystem.CurrentRegistry);
            return crop.Seed(species, _reagents != null ? _reagents[species - 1] : Array.Empty<ReagentGene>());
        }

        /// <inheritdoc/>
        public IReadOnlyList<ushort> MutationsOf(ushort species)
        {
            if (Get(species) == null)
            {
                return Array.Empty<ushort>();
            }

            _mutations ??= Array.ConvertAll(_species, crop => ToIds(crop.Mutations));
            return _mutations[species - 1];
        }

        /// <inheritdoc/>
        public PlantTrait GraftGeneOf(ushort species)
        {
            PlantSpecies crop = Get(species);
            return crop != null ? crop.GraftGene : PlantTrait.None;
        }

        /// <inheritdoc/>
        public IReadOnlyList<ushort> WildSpecies => _wild ??= ToIds(Array.FindAll(_species, crop => crop.Wild));

        /// <summary>Looks its crops' reagents up in <paramref name="registry"/>, once for each registry.</summary>
        [ReagentIdBoundary("the crops' authored reagent ids, resolved once for a registry")]
        internal bool Resolve(ReagentRegistry registry)
        {
            if (registry == null)
            {
                return false;
            }

            if (_registry == registry && _reagents != null)
            {
                return true;
            }

            _registry = registry;
            _chemistry = new TrayChemistry(registry);
            _reagents = new ReagentGene[_species.Length][];
            for (int i = 0; i < _species.Length; i++)
            {
                var genes = new List<ReagentGene>();
                foreach (PlantSpecies.AuthoredReagent authored in _species[i].AuthoredReagents)
                {
                    ushort reagent = registry.IndexOf(authored.ReagentId);
                    if (reagent != ReagentRegistry.None)
                    {
                        genes.Add(new ReagentGene(reagent, authored.Rate));
                    }
                }

                _reagents[i] = genes.ToArray();
            }

            return true;
        }

        private ushort[] ToIds(IReadOnlyList<PlantSpecies> crops)
        {
            var ids = new List<ushort>(crops.Count);
            foreach (PlantSpecies crop in crops)
            {
                ushort id = IdOf(crop);
                if (id != 0)
                {
                    ids.Add(id);
                }
            }

            return ids.ToArray();
        }
    }
}
