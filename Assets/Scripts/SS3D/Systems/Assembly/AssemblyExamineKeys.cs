namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Localization keys and English fallbacks for machine frames, circuit boards and assembly items.
    /// Seeded into the Examine localization table by <c>AssemblyExamineSetup</c>.
    /// </summary>
    public static class AssemblyExamineKeys
    {
        public const string FrameEmpty = "examine.assembly.frame_empty";
        public const string FrameEmptyFallback = "An empty machine frame. Add 5 cable to wire it.";

        public const string FrameWired = "examine.assembly.frame_wired";
        public const string FrameWiredFallback = "A wired machine frame. Install a circuit board, or use wirecutters to remove the cable.";

        public const string FrameBoard = "examine.assembly.frame_board";
        public const string FrameBoardFallback = "Circuit board installed: {0}.";

        public const string FrameMissingParts = "examine.assembly.frame_missing_parts";
        public const string FrameMissingPartsFallback = "Still needs: {0}. A crowbar would pry the board and parts out.";

        public const string FrameReadyBolted = "examine.assembly.frame_ready_bolted";
        public const string FrameReadyBoltedFallback = "All parts installed. Use a screwdriver to finish the {0}.";

        public const string FrameReadyUnbolted = "examine.assembly.frame_ready_unbolted";
        public const string FrameReadyUnboltedFallback = "All parts installed. Bolt it down first with a wrench, then finish it with a screwdriver.";

        public const string FrameLoose = "examine.assembly.frame_loose";
        public const string FrameLooseFallback = "It is unbolted. Pull it into place and use a wrench to bolt it down.";

        public const string FrameLooseEmpty = "examine.assembly.frame_loose_empty";
        public const string FrameLooseEmptyFallback = "It is unbolted. Use a wrench to bolt it down, or a welder to cut it apart.";

        public const string FrameBolted = "examine.assembly.frame_bolted";
        public const string FrameBoltedFallback = "It is bolted to the floor.";

        public const string FrameBoltedEmpty = "examine.assembly.frame_bolted_empty";
        public const string FrameBoltedEmptyFallback = "It is bolted to the floor. Unbolt it with a wrench before cutting it apart.";

        public const string BoardParts = "examine.assembly.board_parts";
        public const string BoardPartsFallback = "Required parts: {0}.";

        public const string MachineTeardownHint = "examine.assembly.machine_teardown";
        public const string MachineTeardownHintFallback = "A crowbar would deconstruct it back to a frame.";

        // Prefab ExamineData name & description keys
        public const string AssemblyFrameNameKey = "furniture.machines.assembly_frame.name";
        public const string AssemblyFrameName = "Machine frame";
        public const string AssemblyFrameDescKey = "furniture.machines.assembly_frame.desc";
        public const string AssemblyFrameDesc = "A bare steel machine chassis waiting for wiring, a circuit board and parts.";

        public const string CellChargerBoardNameKey = "items.parts.circuit_boards.cell_charger.name";
        public const string CellChargerBoardName = "Cell charger circuit board";
        public const string CellChargerBoardDescKey = "items.parts.circuit_boards.cell_charger.desc";
        public const string CellChargerBoardDesc = "A machine circuit board for building a power cell charger.";

        public const string MicrowaveBoardNameKey = "items.parts.circuit_boards.microwave.name";
        public const string MicrowaveBoardName = "Microwave circuit board";
        public const string MicrowaveBoardDescKey = "items.parts.circuit_boards.microwave.desc";
        public const string MicrowaveBoardDesc = "A machine circuit board for building a microwave.";

        public const string CapacitorNameKey = "items.parts.machine_parts.capacitor.name";
        public const string CapacitorName = "Capacitor";
        public const string CapacitorDescKey = "items.parts.machine_parts.capacitor.desc";
        public const string CapacitorDesc = "A basic stock capacitor used in machine construction.";

        public const string WiredRodNameKey = "items.materials.wired_rod.name";
        public const string WiredRodName = "Wired rod";
        public const string WiredRodDescKey = "items.materials.wired_rod.desc";
        public const string WiredRodDesc = "A steel rod tightly wrapped with cable. A glass shard would make a makeshift spear.";

        public const string MakeshiftSpearNameKey = "items.weapons.makeshift_spear.name";
        public const string MakeshiftSpearName = "Makeshift spear";
        public const string MakeshiftSpearDescKey = "items.weapons.makeshift_spear.desc";
        public const string MakeshiftSpearDesc = "A jagged glass shard lashed to a steel rod. Crude, but sharp.";

        public static readonly (string Key, string English)[] All =
        {
            (FrameEmpty, FrameEmptyFallback),
            (FrameWired, FrameWiredFallback),
            (FrameBoard, FrameBoardFallback),
            (FrameMissingParts, FrameMissingPartsFallback),
            (FrameReadyBolted, FrameReadyBoltedFallback),
            (FrameReadyUnbolted, FrameReadyUnboltedFallback),
            (FrameLoose, FrameLooseFallback),
            (FrameLooseEmpty, FrameLooseEmptyFallback),
            (FrameBolted, FrameBoltedFallback),
            (FrameBoltedEmpty, FrameBoltedEmptyFallback),
            (BoardParts, BoardPartsFallback),
            (MachineTeardownHint, MachineTeardownHintFallback),
            (AssemblyFrameNameKey, AssemblyFrameName),
            (AssemblyFrameDescKey, AssemblyFrameDesc),
            (CellChargerBoardNameKey, CellChargerBoardName),
            (CellChargerBoardDescKey, CellChargerBoardDesc),
            (MicrowaveBoardNameKey, MicrowaveBoardName),
            (MicrowaveBoardDescKey, MicrowaveBoardDesc),
            (CapacitorNameKey, CapacitorName),
            (CapacitorDescKey, CapacitorDesc),
            (WiredRodNameKey, WiredRodName),
            (WiredRodDescKey, WiredRodDesc),
            (MakeshiftSpearNameKey, MakeshiftSpearName),
            (MakeshiftSpearDescKey, MakeshiftSpearDesc),
        };
    }
}
