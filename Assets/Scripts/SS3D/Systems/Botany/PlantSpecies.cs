using System;
using System.Collections.Generic;
using SS3D.Data.AssetDatabases;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// One crop (botany.md §4): the numbers its seeds start with, what it can turn into, how it looks as it grows, and the
    /// items its harvest and its seeds are.
    /// </summary>
    [CreateAssetMenu(fileName = "Plant", menuName = "SS3D/Botany/Plant Species")]
    public sealed class PlantSpecies : ScriptableObject
    {
        /// <summary>A reagent in its produce, by id; resolved when the catalog is built.</summary>
        [Serializable]
        public struct AuthoredReagent
        {
            public string ReagentId;

            [Range(0f, 1f)]
            public float Rate;
        }

        /// <summary>One look: a mesh and its materials.</summary>
        [Serializable]
        public struct Look
        {
            public Mesh Mesh;
            public Material[] Materials;
        }

        [Header("Names")]
        [SerializeField] private string _displayName;

        [Header("Its seeds' numbers")]
        [SerializeField] private int _potency = 10;
        [SerializeField] private int _yield = 3;
        [SerializeField] private int _maturation = 6;
        [SerializeField] private int _production = 6;
        [SerializeField] private int _lifespan = 25;
        [SerializeField] private int _endurance = 15;
        [SerializeField] private float _instability = 5f;
        [SerializeField] private int _weedRate = 1;
        [SerializeField] private int _weedChance = 5;
        [SerializeField] private PlantTrait _traits;
        [SerializeField] private AuthoredReagent[] _reagents = Array.Empty<AuthoredReagent>();

        [Tooltip("The gene a graft of it passes on.")]
        [SerializeField] private PlantTrait _graftGene = PlantTrait.PerennialGrowth;

        [SerializeField] private PlantSpecies[] _mutations = Array.Empty<PlantSpecies>();

        [Tooltip("Comes up by itself in a tray full of weeds.")]
        [SerializeField] private bool _wild;

        [Header("Looks")]
        [Tooltip("As it grows, youngest first.")]
        [SerializeField] private Look[] _stages = Array.Empty<Look>();

        [Tooltip("Bearing produce.")]
        [SerializeField] private Look _ripe;

        [SerializeField] private Look _dead;

        [Header("Items")]
        [SerializeField] private ObjectAssetReference _produce;
        [SerializeField] private ObjectAssetReference _seeds;

        public string DisplayName => _displayName;

        public PlantTrait GraftGene => _graftGene;

        public IReadOnlyList<PlantSpecies> Mutations => _mutations;

        public IReadOnlyList<AuthoredReagent> AuthoredReagents => _reagents;

        public bool Wild => _wild;

        public IReadOnlyList<Look> Stages => _stages;

        public Look Ripe => _ripe;

        public Look Dead => _dead;

        public ObjectAssetReference Produce => _produce;

        public ObjectAssetReference Seeds => _seeds;

        /// <summary>A fresh seed of it, as <paramref name="id"/>, with <paramref name="reagents"/> already resolved.</summary>
        internal SeedGenome Seed(ushort id, ReagentGene[] reagents)
        {
            var genome = new SeedGenome
            {
                Species = id,
                Potency = _potency,
                Yield = _yield,
                Maturation = _maturation,
                Production = _production,
                Lifespan = _lifespan,
                Endurance = _endurance,
                Instability = _instability,
                WeedRate = _weedRate,
                WeedChance = _weedChance,
                Traits = _traits,
                Reagents = reagents,
            };
            genome.Clamp();
            return genome;
        }
    }
}
