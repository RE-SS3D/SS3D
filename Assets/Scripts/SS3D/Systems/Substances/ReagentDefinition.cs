using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    [CreateAssetMenu(menuName = "SS3D/Substances/Reagent Definition")]
    public sealed class ReagentDefinition : ScriptableObject
    {
        [SerializeField] private string _id;
        [SerializeField] private string _displayName;
        [SerializeField] private ReagentCategory _category = ReagentCategory.Industrial;
        [SerializeField] private Color _color = Color.white;
        [SerializeField] private float _molarMass = 18f;
        [SerializeField] private float _millilitersPerMole = 18f;
        [SerializeField] private float _boilingPointKelvin = 373.15f;
        [SerializeField] private float _freezingPointKelvin = 273.15f;
        [SerializeField] private float _flashPointKelvin = float.PositiveInfinity;

        [Header("Body")]
        [Tooltip("Share of it in the blood a healthy liver clears a second (0.05 is 5 %), at least a twentieth of a mL.")]
        [SerializeField] private float _metabolismRate = 0.05f;

        [Tooltip("mL in the blood above which it poisons (chemistry.md §8); past the blood's 500 mL, never.")]
        [SerializeField] private float _overdoseThresholdMl = 1000f;

        [Tooltip("What it does to the body's pools while it is in the blood, per mL a second.")]
        [SerializeField] private ReagentBodyEffect[] _bodyEffects = Array.Empty<ReagentBodyEffect>();

        [Tooltip("How strong a drink it is, on /tg/'s boozepwr scale: beer 25, whiskey 75, 0 for anything that makes nobody drunk.")]
        [SerializeField] private float _alcoholStrength;

        [Tooltip("A medicine: used up at its own rate whatever state the liver is in, so a dose is worth the same in every patient.")]
        [SerializeField] private bool _clearsWithoutLiver;

        [Tooltip("While any is in the blood, a critical body's heart and brain stop failing (epinephrine).")]
        [SerializeField] private bool _holdsCritical;

        [Tooltip("mL in the blood from which it dulls pain, and hides it from the patient (morphine). 0: it doesn't.")]
        [SerializeField] private float _painkillerFromMl;

        [Tooltip("mL held in the blood that puts a body to sleep (chemistry.md §8). 0: it doesn't.")]
        [SerializeField] private float _sedationMl;

        [Tooltip("mL held in the blood that make a full trip (chemistry.md §8b). 0: it is no hallucinogen.")]
        [SerializeField] private float _tripMl;

        [Tooltip("A stimulant (nicotine): while any is in the blood, the body gets up sooner and doesn't shake (smoking.md §2a).")]
        [SerializeField] private bool _isStimulant;

        [Tooltip("What using it up gets a body hooked on (chemistry.md §8c). A drink's is alcohol, whatever this says.")]
        [SerializeField] private AddictionKind _addiction;

        [Tooltip("mL used up that get a clean body hooked. A drink's follows from its strength.")]
        [SerializeField] private float _hooksAfterMl;

        [Header("Heat")]
        [Tooltip("J per mole per kelvin while frozen.")]
        [SerializeField] private float _solidHeatCapacity = 38f;

        [Tooltip("J per mole per kelvin as a liquid.")]
        [SerializeField] private float _liquidHeatCapacity = 75f;

        [Tooltip("J per mole per kelvin as a gas. For a gas atmos carries this is its specific heat there, in atmos's tuned "
                 + "units (oxygen 2, nitrogen 20), which keep the tuned fire; the liquid and solid ones are real.")]
        [SerializeField] private float _gasHeatCapacity = 20f;

        [Tooltip("J per mole taken to melt it, and given back when it freezes.")]
        [SerializeField] private float _latentHeatOfFusion = 6000f;

        [Tooltip("J per mole taken to boil it, and given back when it condenses.")]
        [SerializeField] private float _latentHeatOfVaporisation = 40000f;

        [Tooltip("What it is as a gas in a room's air, for a reagent atmos carries.")]
        [SerializeField] private ReagentGasForm _gasForm = new();

        [Tooltip("How it looks and behaves once it lies on a floor.")]
        [SerializeField] private FloorLiquidTraits _floor = new();

        public string Id => string.IsNullOrEmpty(_id) ? name : _id;
        public string DisplayName => string.IsNullOrEmpty(_displayName) ? name : _displayName;
        public ReagentCategory Category => _category;
        public Color Color => _color;
        public float MolarMass => _molarMass;
        public float MillilitersPerMole => _millilitersPerMole;
        public float BoilingPointKelvin => _boilingPointKelvin;
        public float FreezingPointKelvin => _freezingPointKelvin;
        public float FlashPointKelvin =>
            _flashPointKelvin >= 1e30f ? float.PositiveInfinity : _flashPointKelvin;
        public float MetabolismRate => _metabolismRate;
        public float OverdoseThresholdMl => _overdoseThresholdMl;
        public IReadOnlyList<ReagentBodyEffect> BodyEffects => _bodyEffects ?? Array.Empty<ReagentBodyEffect>();
        public float AlcoholStrength => _alcoholStrength;
        public bool ClearsWithoutLiver => _clearsWithoutLiver;
        public bool HoldsCritical => _holdsCritical;
        public float PainkillerFromMl => _painkillerFromMl;
        public float SedationMl => _sedationMl;
        public float TripMl => _tripMl;
        public bool IsStimulant => _isStimulant;
        public AddictionKind Addiction => _alcoholStrength > 0f ? AddictionKind.Alcohol : _addiction;

        /// <summary>For a drink, /tg/'s 150 less its boozepwr, at least 50, in units of 5 mL (<c>alcohol_reagents.dm</c>).</summary>
        public float HooksAfterMl => _alcoholStrength > 0f ? Mathf.Max(50f, 150f - _alcoholStrength) * 5f : _hooksAfterMl;
        public FloorLiquidTraits Floor => _floor;
        public float SolidHeatCapacity => _solidHeatCapacity;
        public float LiquidHeatCapacity => _liquidHeatCapacity;
        public float GasHeatCapacity => _gasHeatCapacity;
        public float LatentHeatOfFusion => _latentHeatOfFusion;
        public float LatentHeatOfVaporisation => _latentHeatOfVaporisation;

        /// <summary>What it is as a gas, when atmos carries it; null for one it doesn't.</summary>
        public ReagentGasForm GasForm => _gasForm != null && _gasForm.Enabled ? _gasForm : null;

        public bool HasGasForm => GasForm != null;

        /// <summary>Short name on machine panels: its gas symbol, else its name.</summary>
        public string Symbol => GasForm != null && !string.IsNullOrEmpty(GasForm.Symbol) ? GasForm.Symbol : DisplayName;

        /// <summary>Whether it is a liquid in a room's air: what boils colder than that is a gas, and pools nowhere.</summary>
        public bool IsLiquidAtRoomTemperature => _boilingPointKelvin > SubstanceConstants.DefaultAmbientKelvin;

        public float VolumeMlToMoles(float volumeMl)
        {
            if (_millilitersPerMole <= 0f)
            {
                return 0f;
            }

            return volumeMl / _millilitersPerMole;
        }

        public float MolesToVolumeMl(float moles) => moles * _millilitersPerMole;
    }
}
