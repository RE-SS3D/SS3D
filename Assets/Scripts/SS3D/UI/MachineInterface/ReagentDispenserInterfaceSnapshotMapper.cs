using System;
using System.Globalization;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Substances;
using SS3D.UI.MachineInterface.Bindings;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The dispenser panel's rules (UI bible "Reagent dispensers"): one press pours the vessel's own amount, so the taps are
    /// off with no vessel, a closed or full one, or a store that can't pay for the press; the chip says which, and a press
    /// shows what it poured for a moment.
    /// </summary>
    public static class ReagentDispenserInterfaceSnapshotMapper
    {
        private const float KelvinAtZeroCelsius = 273.15f;

        // Below this the vessel reads chilled, above the next warm, then hot.
        private const float ChilledBelowKelvin = 283.15f;
        private const float WarmAboveKelvin = 303.15f;
        private const float HotAboveKelvin = 333.15f;

        private const float EpsilonMl = 0.01f;

        public static ReagentDispenserInterfaceViewModel ToViewModel(ReagentDispenserInterfaceSnapshot snapshot)
        {
            bool drinks = snapshot.Drinks;
            var model = new ReagentDispenserInterfaceViewModel
            {
                Drinks = drinks,
                Title = !drinks ? "Chem dispenser" : string.IsNullOrEmpty(snapshot.Title) ? "Drinks dispenser" : snapshot.Title,
                ModelLabel = drinks ? "BD-1 · drinks dispenser" : "CD-2 · chemical dispenser",
                Subtitle = snapshot.Subtitle,
                Taps = snapshot.Taps ?? Array.Empty<DispenserReagentRow>(),
                StepsMl = snapshot.StepsMl ?? Array.Empty<int>(),
                PourWords = snapshot.DispenseKelvin > 0f ? $"Pours {Words(snapshot.DispenseKelvin)}, at {Celsius(snapshot.DispenseKelvin)}" : string.Empty,
            };

            float roomMl = Mathf.Max(0f, snapshot.CapacityMl - snapshot.VolumeMl);
            float stepMl = model.StepsMl.Length > 0 ? model.StepsMl[Mathf.Clamp(snapshot.StepIndex, 0, model.StepsMl.Length - 1)] : 0f;
            float pourMl = DispenserRules.PourMl(stepMl, roomMl);
            bool full = snapshot.HasVessel && roomMl <= EpsilonMl;
            bool drained = snapshot.HasVessel && !full && pourMl > snapshot.ChargeMl;
            string vessel = string.IsNullOrEmpty(snapshot.VesselName) ? "vessel" : snapshot.VesselName;

            SetCharge(model, snapshot, drained);
            model.Vessel = VesselPanelModel.Of(
                new VesselSnapshot
                {
                    Has = snapshot.HasVessel, Name = snapshot.VesselName, CapacityMl = snapshot.CapacityMl, VolumeMl = snapshot.VolumeMl,
                    Kelvin = snapshot.VesselKelvin, Contents = snapshot.Contents,
                },
                drinks ? "A glass, a mug, a shaker" : "Use an open vessel on the machine: a beaker, a glass, a mug");
            model.Vessel.Full = full;
            if (!drinks)
            {
                (model.Medicines, model.Steps) = DispenserRecipeBook.Of(SubstancesSubSystem.CurrentRegistry);
            }

            model.StepIndex = snapshot.HasVessel ? Mathf.Clamp(snapshot.StepIndex, 0, Mathf.Max(0, model.StepsMl.Length - 1)) : -1;
            model.AmountsEnabled = snapshot.HasVessel && model.StepsMl.Length > 0;
            model.AmountsHint = model.AmountsEnabled ? "mL, the vessel’s own amounts" : "The vessel’s amounts";

            bool poured = snapshot.HasVessel && snapshot.PouredMl > 0f && snapshot.PouredTap >= 0 && snapshot.PouredTap < model.Taps.Length;
            model.LitTap = poured ? snapshot.PouredTap : -1;
            model.TapsEnabled = snapshot.HasVessel && snapshot.VesselOpen && !full && !drained;

            if (!snapshot.HasVessel)
            {
                SetStatus(model, StatusTone.Warning, "No vessel", "Put one in");
                model.TapsHint = drinks ? "Put a glass in first" : "Put a vessel in first";
            }
            else if (poured)
            {
                string tap = model.Taps[snapshot.PouredTap].Name;
                SetStatus(model, StatusTone.Success, $"+{Ml(snapshot.PouredMl)} mL", tap);
                model.TapsHint = $"Poured {Ml(snapshot.PouredMl)} mL of {tap}";
            }
            else if (!snapshot.VesselOpen)
            {
                SetStatus(model, StatusTone.Warning, "Closed", "Open it first");
                model.TapsHint = $"The {vessel.ToLowerInvariant()} is closed";
            }
            else if (full)
            {
                SetStatus(model, StatusTone.Warning, "Full", "Take it out");
                model.TapsHint = $"The {vessel.ToLowerInvariant()} is full";
            }
            else if (drained)
            {
                SetStatus(model, StatusTone.Warning, "Recharging", $"{Mathf.FloorToInt(snapshot.ChargeMl)} mL left");
                model.TapsHint = $"Not enough charge for {Ml(pourMl)} mL";
            }
            else
            {
                SetStatus(model, StatusTone.Success, "Ready", string.Empty);
                model.TapsHint = "Press a tap to pour";
            }

            return model;
        }

        /// <summary>"22 °C": Celsius to a tenth, the tenth dropped when it is 0.</summary>
        public static string Celsius(float kelvin) =>
            (kelvin - KelvinAtZeroCelsius).ToString("0.#", CultureInfo.InvariantCulture) + " °C";

        /// <summary>"107 °C": whole degrees.</summary>
        public static string WholeCelsius(float kelvin) =>
            Mathf.RoundToInt(kelvin - KelvinAtZeroCelsius).ToString(CultureInfo.InvariantCulture) + " °C";

        /// <summary>How warm <paramref name="kelvin"/> is to the hand.</summary>
        public static string Words(float kelvin) =>
            kelvin < ChilledBelowKelvin ? "chilled"
            : kelvin > HotAboveKelvin ? "hot"
            : kelvin > WarmAboveKelvin ? "warm"
            : "room temperature";

        public static string Ml(float ml) => ml.ToString("0.#", CultureInfo.InvariantCulture);

        private static void SetCharge(ReagentDispenserInterfaceViewModel model, ReagentDispenserInterfaceSnapshot snapshot, bool drained)
        {
            int left = Mathf.FloorToInt(snapshot.ChargeMl + EpsilonMl);
            bool topped = snapshot.ChargeMl >= snapshot.StoreMl - EpsilonMl;
            model.ChargeFraction = snapshot.StoreMl > 0f ? Mathf.Clamp01(snapshot.ChargeMl / snapshot.StoreMl) : 0f;
            model.ChargeLow = drained;
            model.ChargeWords = topped || snapshot.RefillMlPerSecond <= 0f
                ? $"{left} mL left"
                : $"{left} mL left · refills {Ml(snapshot.RefillMlPerSecond)} mL a second";
        }

        private static void SetStatus(ReagentDispenserInterfaceViewModel model, StatusTone tone, string headline, string words)
        {
            model.StatusTone = tone;
            model.StatusHeadline = headline;
            model.StatusWords = words;
        }

        /// <summary>"22 °C · room temperature".</summary>
        public static string TemperatureLine(float kelvin) => $"{Celsius(kelvin)} · {Words(kelvin)}";

        internal static string Capitalised(string name) =>
            name.Length > 0 ? char.ToUpperInvariant(name[0]) + name.Substring(1) : name;
    }
}
