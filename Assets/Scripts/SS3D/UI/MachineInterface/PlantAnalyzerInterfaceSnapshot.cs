using SS3D.Systems.Botany;

namespace SS3D.UI.MachineInterface
{
    /// <summary>One reading of a plant analyzer (/tg/ <c>plant_analyzer</c>).</summary>
    public struct PlantAnalyzerInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public PlantAnalyzerSubjectKind Kind;

        /// <summary>False once the holder walked off: the last reading stays on screen.</summary>
        public bool Live;

        /// <summary>The plant's genes; none for an empty tray.</summary>
        public SeedGenome Genome;

        /// <summary>What a piece of its produce holds.</summary>
        public DispenserReagentRow[] Reagents;

        // A tray's own, all zero for anything else.
        public bool Dead;
        public bool Ready;
        public int Age;
        public float Health;
        public float Water;
        public float Nutriment;
        public float Weeds;
        public float Pests;
        public float Toxicity;
    }
}
