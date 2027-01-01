using SS3D.Systems.Botany;
using SS3D.UI.MachineInterface.Bindings;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>The biogenerator panel's rules: a missing vessel first, then grinding, then whether it can pay for anything.</summary>
    public static class BiogeneratorInterfaceSnapshotMapper
    {
        public static BiogeneratorInterfaceViewModel ToViewModel(BiogeneratorInterfaceSnapshot snapshot)
        {
            DispenserReagentRow[] products = snapshot.Products ?? System.Array.Empty<DispenserReagentRow>();
            int[] steps = snapshot.StepsMl ?? System.Array.Empty<int>();
            VesselSnapshot vessel = snapshot.Vessel;
            float room = vessel.CapacityMl - vessel.VolumeMl;
            bool full = vessel.Has && room <= 0.01f;
            float wanted = snapshot.StepIndex >= 0 && snapshot.StepIndex < steps.Length ? steps[snapshot.StepIndex] : 0f;
            float press = vessel.Has ? Mathf.Min(wanted, room) : 0f;
            var can = new bool[products.Length];
            bool any = false;
            for (int i = 0; i < can.Length; i++)
            {
                can[i] = press > 0f && press <= products[i].Ml + 0.001f;
                any |= can[i];
            }

            var model = new BiogeneratorInterfaceViewModel
            {
                Subtitle = snapshot.Subtitle,
                Products = products,
                CanPour = can,
                LitProduct = snapshot.PouredProduct,
                Biomass = ReagentDispenserInterfaceSnapshotMapper.Ml(snapshot.Biomass),
                HopperWords = snapshot.Waiting > 0
                    ? $"{snapshot.Waiting} of {BiogeneratorRules.HopperSize} waiting to be ground"
                    : "Hopper empty: use produce on the machine",
                HopperFraction = Mathf.Clamp01(snapshot.Waiting / (float)BiogeneratorRules.HopperSize),
                StepsMl = steps,
                StepIndex = snapshot.StepIndex,
                Vessel = VesselPanelModel.Of(vessel, "Use an open vessel on the machine"),
            };
            model.Vessel.Full = full;
            (model.StatusTone, model.StatusHeadline, model.StatusWords) =
                !vessel.Has ? (StatusTone.Warning, "No vessel", "Put one in")
                : snapshot.Waiting > 0 ? (StatusTone.Info, "Grinding", string.Empty)
                : full ? (StatusTone.Warning, "Vessel full", string.Empty)
                : any ? (StatusTone.Success, "Ready", string.Empty)
                : (StatusTone.Warning, "Low biomass", "Load produce");
            return model;
        }
    }
}
