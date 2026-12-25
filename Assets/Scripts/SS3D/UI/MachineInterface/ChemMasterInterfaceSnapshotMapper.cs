using System;
using SS3D.Systems.Chemistry;
using SS3D.UI.MachineInterface.Bindings;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>The ChemMaster panel's rules (UI bible "ChemMaster"): what goes in, how many that makes, and what stays behind.</summary>
    public static class ChemMasterInterfaceSnapshotMapper
    {
        private const float EpsilonMl = 0.05f;

        public static ChemMasterInterfaceViewModel ToViewModel(ChemMasterInterfaceSnapshot snapshot)
        {
            int size = Mathf.Clamp(snapshot.SizeIndex, 0, ChemMasterRules.Sizes(snapshot.Bottles).Count - 1);
            float each = ChemMasterRules.Sizes(snapshot.Bottles)[size];
            bool picked = snapshot.PickedMl > EpsilonMl;
            string noun = (snapshot.Bottles ? "bottle" : "pill") + (snapshot.Count == 1 ? string.Empty : "s");
            var model = new ChemMasterInterfaceViewModel
            {
                Subtitle = snapshot.Subtitle,
                Vessel = VesselPanelModel.Of(snapshot.Vessel, "Use a beaker on the machine"),
                Reagents = snapshot.Reagents ?? Array.Empty<ushort>(),
                Picked = snapshot.Picked ?? Array.Empty<bool>(),
                Bottles = snapshot.Bottles,
                SizesMl = ChemMasterRules.Sizes(snapshot.Bottles),
                SizeIndex = size,
                Sum = "×" + snapshot.Count,
                Making = snapshot.Planned > 0,
                Planned = snapshot.Planned,
                Made = snapshot.Made,
                CanMake = snapshot.Count > 0,
                MakeText = snapshot.Count > 0 ? $"Make {snapshot.Count} {noun}" : "Make",
            };

            float stays = snapshot.PickedMl - snapshot.Count * each;
            model.SumWords = snapshot.Count > 0
                ? $"{snapshot.Main} {noun}{(snapshot.Bottles ? string.Empty : snapshot.Count == 1 ? ", in a pill bottle" : ", in one pill bottle")}"
                  + (stays > EpsilonMl ? $" · {ReagentDispenserInterfaceSnapshotMapper.Ml(stays)} mL stays" : string.Empty)
                : picked ? $"Not enough for one of {ReagentDispenserInterfaceSnapshotMapper.Ml(each)} mL" : "Switch on what goes in";

            (model.StatusTone, model.StatusHeadline, model.StatusWords) =
                !snapshot.Vessel.Has ? (StatusTone.Warning, "No vessel", "Put one in")
                : model.Making ? (StatusTone.Info, "Making", $"{snapshot.Made} of {snapshot.Planned}")
                : snapshot.Vessel.VolumeMl <= EpsilonMl ? (StatusTone.Warning, "Empty", "Nothing to pack")
                : !picked ? (StatusTone.Warning, "Nothing picked", string.Empty)
                : snapshot.Count <= 0 ? (StatusTone.Warning, "Too little", "Pick a smaller size")
                : (StatusTone.Success, "Ready", string.Empty);
            return model;
        }
    }
}
