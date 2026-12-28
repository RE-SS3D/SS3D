namespace SS3D.UI.MachineInterface
{
    /// <summary>What the biogenerator's panel shows: names and colours travel with it, so a client needs no registry.</summary>
    public struct BiogeneratorInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string Subtitle;

        /// <summary>What it makes; each row's mL is what its biomass can pay for.</summary>
        public DispenserReagentRow[] Products;

        public float Biomass;

        /// <summary>Pieces of produce waiting in the hopper.</summary>
        public int Waiting;

        /// <summary>The product a press just poured, or -1.</summary>
        public int PouredProduct;

        public int[] StepsMl;

        public int StepIndex;

        public VesselSnapshot Vessel;
    }
}
