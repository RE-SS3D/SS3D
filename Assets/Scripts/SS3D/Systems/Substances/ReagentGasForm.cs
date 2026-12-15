using System;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// What a reagent is as a gas in a room's air, for the reagents that atmos carries (2026-12_matter-model.md Decision 5).
    /// Its heat capacity as a gas is the reagent's <see cref="ReagentDefinition.GasHeatCapacity"/>.
    /// </summary>
    [Serializable]
    public sealed class ReagentGasForm
    {
        [Tooltip("Atmos carries it: it gets a gas index when the registry is built.")]
        [SerializeField] private bool _enabled;

        [SerializeField] private GasVisualProfile _visualProfile;

        [Tooltip("Short name on machine panels, such as CO2. Empty uses the reagent's name.")]
        [SerializeField] private string _symbol;

        [SerializeField] private Color32 _panelColor = new(138, 141, 146, 255);

        [Tooltip("Scrubbers' Toxins setting takes every gas with this set.")]
        [SerializeField] private bool _toxic;

        [Tooltip("It turns back into its liquid in cold or saturated air (water vapour). Plasma never does.")]
        [SerializeField] private bool _condenses;

        public ReagentGasForm()
        {
        }

        public ReagentGasForm(GasVisualProfile visualProfile, string symbol, Color32 panelColor, bool toxic, bool condenses = false)
        {
            _enabled = true;
            _visualProfile = visualProfile;
            _symbol = symbol;
            _panelColor = panelColor;
            _toxic = toxic;
            _condenses = condenses;
        }

        public bool Enabled => _enabled;
        public GasVisualProfile VisualProfile => _visualProfile;
        public string Symbol => _symbol;
        public Color32 PanelColor => _panelColor;
        public bool IsToxic => _toxic;
        public bool Condenses => _condenses;
    }
}
