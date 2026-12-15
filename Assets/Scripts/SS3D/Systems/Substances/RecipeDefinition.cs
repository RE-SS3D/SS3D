using System;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    [CreateAssetMenu(menuName = "SS3D/Substances/Recipe Definition")]
    public sealed class RecipeDefinition : ScriptableObject
    {
        [Serializable]
        public struct RecipeComponent
        {
            public string ReagentId;
            public float RelativeAmount;
        }

        [SerializeField] private string _id;
        [SerializeField] private RecipeComponent[] _ingredients = Array.Empty<RecipeComponent>();
        [SerializeField] private RecipeComponent[] _results = Array.Empty<RecipeComponent>();
        [SerializeField] private string _catalystReagentId;
        [SerializeField] private float _minimumTemperatureKelvin = float.NegativeInfinity;
        [SerializeField] private float _maximumTemperatureKelvin = float.PositiveInfinity;
        [Tooltip("Joules released for each mole of ingredients it uses; negative for one that takes heat in. A container's "
                 + "temperature moves by this over its heat capacity, so the same reaction warms a vial more than a beaker.")]
        [SerializeField] private float _energyPerMole;
        [SerializeField] private HazardKind _nearMissHazard = HazardKind.GasRelease;

        public string Id => string.IsNullOrEmpty(_id) ? name : _id;
        public RecipeComponent[] Ingredients => _ingredients;
        public RecipeComponent[] Results => _results;
        public string CatalystReagentId => _catalystReagentId;
        public float MinimumTemperatureKelvin => _minimumTemperatureKelvin;
        public float MaximumTemperatureKelvin => _maximumTemperatureKelvin;
        public float EnergyPerMole => _energyPerMole;
        public HazardKind NearMissHazard => _nearMissHazard;

        public bool RequiresCatalyst => !string.IsNullOrEmpty(_catalystReagentId);

        public bool TemperatureSatisfied(float temperatureKelvin)
        {
            return temperatureKelvin >= _minimumTemperatureKelvin
                && temperatureKelvin <= _maximumTemperatureKelvin;
        }
    }
}
