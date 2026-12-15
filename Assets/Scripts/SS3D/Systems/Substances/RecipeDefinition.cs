using System;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>How a recipe runs (2026-12_matter-model.md, Reactions).</summary>
    public enum RecipeMode
    {
        /// <summary>The whole ratio at once, when a container's mix changes or warms.</summary>
        Instant = 0,

        /// <summary>A share a second while its conditions hold: a fire.</summary>
        Rate = 1,
    }

    /// <summary>Where a recipe runs.</summary>
    [Flags]
    public enum RecipePlaces
    {
        None = 0,
        Container = 1,

        /// <summary>A lit floor tile with the cell over it (Decision 96).</summary>
        Floor = 2,

        /// <summary>Gas cells, pipe networks, canisters and tanks.</summary>
        Gas = 4,
    }

    public enum RecipeUnit
    {
        Millilitres = 0,
        Moles = 1,
    }

    /// <summary>
    /// One authored reaction. Its ingredients, products and energy are one batch as written (Decision 90); <see cref="RecipeTable"/>
    /// compiles it, and refuses one <see cref="Validate"/> finds wrong.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Substances/Recipe Definition")]
    public sealed class RecipeDefinition : ScriptableObject
    {
        /// <summary>As a floor fire's first ingredient: any reagent with a flash point (Decision 95).</summary>
        public const string AnyFlammable = "#flammable";

        [Serializable]
        public struct RecipeComponent
        {
            public string ReagentId;
            public float Amount;
            public RecipeUnit Unit;
        }

        [SerializeField] private string _id;
        [SerializeField] private RecipeMode _mode = RecipeMode.Instant;
        [SerializeField] private RecipePlaces _places = RecipePlaces.Container;
        [Tooltip("What one batch uses. A rate recipe's first ingredient is its fuel: the rate is a share of it.")]
        [SerializeField] private RecipeComponent[] _ingredients = Array.Empty<RecipeComponent>();
        [Tooltip("What one batch makes. An instant recipe yields the volume it uses, shared out by these amounts.")]
        [SerializeField] private RecipeComponent[] _results = Array.Empty<RecipeComponent>();
        [SerializeField] private string _catalystReagentId;
        [SerializeField] private float _minimumTemperatureKelvin = float.NegativeInfinity;
        [SerializeField] private float _maximumTemperatureKelvin = float.PositiveInfinity;

        // NaN until authored, so a recipe from before Decision 90 (joules a mole) is refused, not run at the wrong energy.
        [Tooltip("Joules one batch releases; negative for one that takes heat in. A container's temperature moves by this over "
                 + "its heat capacity, so the same reaction warms a vial more than a beaker.")]
        [SerializeField] private float _joulesPerBatch = float.NaN;
        [SerializeField] private HazardKind _nearMissHazard = HazardKind.GasRelease;

        [Header("Rate mode")]
        [Tooltip("It burns where a flame has lit it, at any temperature.")]
        [SerializeField] private bool _needsFlame;
        [Tooltip("Share of the fuel it uses a second, before the temperature's scale.")]
        [SerializeField] private float _sharePerSecond;
        [Tooltip("Batches it uses a second besides, however little there is.")]
        [SerializeField] private float _flatBatchesPerSecond;
        [Tooltip("Scale on the share at the minimum temperature; it gains 1 over the ramp.")]
        [SerializeField] private float _scaleAtMinimum = 1f;
        [Tooltip("Kelvin over the minimum across which the scale gains 1; 0 for a share that temperature doesn't change.")]
        [SerializeField] private float _rampKelvin;

        public string Id => string.IsNullOrEmpty(_id) ? name : _id;
        public RecipeMode Mode => _mode;
        public RecipePlaces Places => _places;
        public RecipeComponent[] Ingredients => _ingredients;
        public RecipeComponent[] Results => _results;
        public string CatalystReagentId => _catalystReagentId;
        public float JoulesPerBatch => _joulesPerBatch;
        public HazardKind NearMissHazard => _nearMissHazard;

        public bool RequiresCatalyst => !string.IsNullOrEmpty(_catalystReagentId);

        public bool BurnsAnyFlammable => _ingredients is { Length: > 0 } && _ingredients[0].ReagentId == AnyFlammable;

        public ReactionRate Rate => new(_minimumTemperatureKelvin, _maximumTemperatureKelvin, _sharePerSecond, _flatBatchesPerSecond,
            _scaleAtMinimum, _rampKelvin);

        /// <summary>What is wrong with it, or null.</summary>
        public string Validate()
        {
            if (_ingredients == null || _ingredients.Length == 0)
            {
                return "has no ingredients";
            }

            if (float.IsNaN(_joulesPerBatch) || float.IsInfinity(_joulesPerBatch))
            {
                return "has no joules a batch (a recipe from before they replaced joules a mole?)";
            }

            for (int i = 0; i < _ingredients.Length; i++)
            {
                if (!(_ingredients[i].Amount > 0f))
                {
                    return $"uses no amount of {_ingredients[i].ReagentId}";
                }

                if (_ingredients[i].ReagentId == AnyFlammable && (i > 0 || _places != RecipePlaces.Floor))
                {
                    return "burns any flammable, which only a floor recipe's first ingredient can be";
                }
            }

            foreach (RecipeComponent result in _results ?? Array.Empty<RecipeComponent>())
            {
                if (!(result.Amount > 0f))
                {
                    return $"makes no amount of {result.ReagentId}";
                }
            }

            return _mode == RecipeMode.Instant ? ValidateInstant() : ValidateRate();
        }

        private string ValidateInstant()
        {
            if (_places != RecipePlaces.Container)
            {
                return "is instant, which only containers run";
            }

            bool moles = Array.Exists(_ingredients, c => c.Unit != RecipeUnit.Millilitres)
                || (_results != null && Array.Exists(_results, c => c.Unit != RecipeUnit.Millilitres));
            return moles ? "is instant, so it goes by millilitres" : null;
        }

        private string ValidateRate()
        {
            if (_places == RecipePlaces.None || (_places & RecipePlaces.Container) != 0)
            {
                return "goes by rate, which containers don't run";
            }

            if (_needsFlame != (_places == RecipePlaces.Floor))
            {
                return "needs a flame exactly when it runs on the floor alone";
            }

            if (RequiresCatalyst)
            {
                return "goes by rate, which takes no catalyst yet";
            }

            return _sharePerSecond > 0f || _flatBatchesPerSecond > 0f ? null : "goes by rate but has none";
        }
    }
}
