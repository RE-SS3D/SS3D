using SS3D.Systems.Chemistry;
using SS3D.UI.MachineInterface.Bindings;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>The heater panel's rules (UI bible "Chemical heater"): fire first, then no vessel, off, what it made, and heating.</summary>
    public static class ChemicalHeaterInterfaceSnapshotMapper
    {
        private const float AtTargetWithinKelvin = 1f;
        private const float WarmFromKelvin = 303.15f;

        public static ChemicalHeaterInterfaceViewModel ToViewModel(ChemicalHeaterInterfaceSnapshot snapshot)
        {
            float target = snapshot.TargetCelsius + HeaterRules.ZeroCelsius;
            bool has = snapshot.Vessel.Has;
            float now = snapshot.Vessel.Kelvin;
            bool there = has && Mathf.Abs(now - target) <= AtTargetWithinKelvin;
            var model = new ChemicalHeaterInterfaceViewModel
            {
                Subtitle = snapshot.Subtitle,
                On = snapshot.On,
                Now = has ? ReagentDispenserInterfaceSnapshotMapper.WholeCelsius(now) : "—",
                NowWords = !has ? "Empty" : !snapshot.On ? ReagentDispenserInterfaceSnapshotMapper.Capitalised(ReagentDispenserInterfaceSnapshotMapper.Words(now))
                    : there ? "At the target" : now < target ? "Rising" : "Falling",
                NowFraction = has ? Along(now) : 0f,
                TargetFraction = Along(target),
                Cold = now < WarmFromKelvin,
                Target = snapshot.TargetCelsius + " °C",
                SwitchHint = snapshot.On ? "Holds the target until you switch it off" : "Off: the beaker drifts back to the room",
                WaitsFor = snapshot.WaitsFor ?? string.Empty,
                WaitsFrom = "from " + ReagentDispenserInterfaceSnapshotMapper.WholeCelsius(snapshot.WaitsForKelvin),
                Vessel = VesselPanelModel.Of(snapshot.Vessel, "Use an open vessel on the machine"),
            };
            bool burns = has && !float.IsInfinity(snapshot.FireKelvin) && target >= snapshot.FireKelvin;
            model.FireWords = burns ? "Catches at " + ReagentDispenserInterfaceSnapshotMapper.WholeCelsius(snapshot.FireKelvin) : string.Empty;

            (model.StatusTone, model.StatusHeadline, model.StatusWords) =
                !has ? (StatusTone.Warning, "No vessel", "Put one in")
                : burns ? (StatusTone.Danger, "Fire risk", model.FireWords)
                : !snapshot.On ? (StatusTone.Neutral, "Off", string.Empty)
                : !string.IsNullOrEmpty(snapshot.Made) ? (StatusTone.Success, "Reacted", snapshot.Made)
                : there ? (StatusTone.Success, "Holding", string.Empty)
                : now < target ? (StatusTone.Warning, "Heating", string.Empty)
                : (StatusTone.Info, "Cooling", string.Empty);
            return model;
        }

        private static float Along(float kelvin) =>
            Mathf.InverseLerp(HeaterRules.LowestCelsius, HeaterRules.HighestCelsius, kelvin - HeaterRules.ZeroCelsius);
    }
}
