using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>A reagent by name and colour, and how much of it: a tap (no amount) or a part of the vessel's contents.</summary>
    public struct DispenserReagentRow
    {
        public string Name;

        public Color32 Color;

        public float Ml;
    }

    /// <summary>
    /// What a reagent dispenser's panel shows (UI bible "Reagent dispensers"): its taps, the vessel's pour amounts, the
    /// charge left in its store and the vessel in its slot. Names and colours travel with it, so a client needs no registry.
    /// </summary>
    public struct ReagentDispenserInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string Subtitle;

        /// <summary>The drinks dispenser: the bar's model, colour and words.</summary>
        public bool Drinks;

        /// <summary>Which of the bar's dispensers it is; empty for the chem one.</summary>
        public string Title;

        public DispenserReagentRow[] Taps;

        /// <summary>Kelvin it pours at; 0 is the air's around it.</summary>
        public float DispenseKelvin;

        public float ChargeMl;

        public float StoreMl;

        public float RefillMlPerSecond;

        public bool HasVessel;

        public string VesselName;

        /// <summary>Whether the vessel takes anything in: open and unlocked.</summary>
        public bool VesselOpen;

        public float CapacityMl;

        public float VolumeMl;

        public float VesselKelvin;

        public DispenserReagentRow[] Contents;

        /// <summary>The vessel's own pour amounts, in mL, and the one picked.</summary>
        public int[] StepsMl;

        public int StepIndex;

        /// <summary>The tap that just poured, or -1; it shows for a moment after the press.</summary>
        public int PouredTap;

        public float PouredMl;
    }
}
