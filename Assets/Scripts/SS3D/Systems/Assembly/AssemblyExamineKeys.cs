#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Localization keys and English fallbacks for machine frames, circuit boards, furniture assembly, and assembly items.
    /// Seeded into the Examine localization table by <c>AssemblyExamineRecipe</c>.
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

        public const string MachineParts = "examine.assembly.machine_parts";
        public const string MachinePartsFallback = "It contains {0}.";

        public const string MachineRunningHint = "examine.assembly.machine_running";
        public const string MachineRunningHintFallback = "Turn it off before deconstructing.";

        // Furniture assembly examine hints
        public const string TableFrameSteelHint = "examine.assembly.table_frame_steel";
        public const string TableFrameSteelHintFallback = "A steel table frame. Apply a steel or glass sheet to fit a tabletop, or use a wrench to dismantle it.";

        public const string TableFrameWoodHint = "examine.assembly.table_frame_wood";
        public const string TableFrameWoodHintFallback = "A wooden table frame. Apply a wood plank or carpet tile to fit a tabletop, or use a wrench to dismantle it.";

        public const string TableDeconstructHint = "examine.assembly.table_deconstruct";
        public const string TableDeconstructHintFallback = "The top is screwed on, and the frame bolts are visible. Use a screwdriver to remove the top, or a wrench to dismantle it.";

        public const string SurfaceClutteredHint = "examine.assembly.surface_cluttered";
        public const string SurfaceClutteredHintFallback = "Clear the items resting on top before taking it apart.";

        public const string WrenchDismantleHint = "examine.assembly.wrench_dismantle";
        public const string WrenchDismantleHintFallback = "Use a wrench to dismantle it.";

        public const string LockerDismantleHint = "examine.assembly.locker_dismantle";
        public const string LockerDismantleHintFallback = "A welder would cut this empty locker apart.";

        public const string LockerNotEmptyHint = "examine.assembly.locker_not_empty";
        public const string LockerNotEmptyHintFallback = "Empty the locker before cutting it apart.";

        public const string LockerBoltedHint = "examine.assembly.locker_bolted";
        public const string LockerBoltedHintFallback = "Unbolt it with a wrench before cutting it apart.";

        // Prefab ExamineData name & description keys
        public const string AssemblyFrameNameKey = "furniture.machines.assembly_frame.name";
        public const string AssemblyFrameName = "Machine frame";
        public const string AssemblyFrameDescKey = "furniture.machines.assembly_frame.desc";
        public const string AssemblyFrameDesc = "A bare steel machine chassis waiting for wiring, a circuit board and parts.";

        public const string CargoPadNameKey = "furniture.machines.cargo_pad.name";
        public const string CargoPadName = "Cargo pad";
        public const string CargoPadDescKey = "furniture.machines.cargo_pad.desc";
        public const string CargoPadDesc = "A heavy receiving pad for station cargo deliveries.";

        public const string CellChargerBoardNameKey = "items.parts.circuit_boards.cell_charger.name";
        public const string CellChargerBoardName = "Cell charger circuit board";
        public const string CellChargerBoardDescKey = "items.parts.circuit_boards.cell_charger.desc";
        public const string CellChargerBoardDesc = "A machine circuit board for building a power cell charger.";

        public const string MicrowaveBoardNameKey = "items.parts.circuit_boards.microwave.name";
        public const string MicrowaveBoardName = "Microwave circuit board";
        public const string MicrowaveBoardDescKey = "items.parts.circuit_boards.microwave.desc";
        public const string MicrowaveBoardDesc = "A machine circuit board for building a microwave.";

        public const string JukeboxBoardNameKey = "items.parts.circuit_boards.jukebox.name";
        public const string JukeboxBoardName = "Jukebox circuit board";
        public const string JukeboxBoardDescKey = "items.parts.circuit_boards.jukebox.desc";
        public const string JukeboxBoardDesc = "A machine circuit board for building a station jukebox.";

        public const string PacManGeneratorBoardNameKey = "items.parts.circuit_boards.pacman_generator.name";
        public const string PacManGeneratorBoardName = "PACMAN generator circuit board";
        public const string PacManGeneratorBoardDescKey = "items.parts.circuit_boards.pacman_generator.desc";
        public const string PacManGeneratorBoardDesc = "A machine circuit board for building a PACMAN portable power generator.";

        public const string CargoPadBoardNameKey = "items.parts.circuit_boards.cargo_pad.name";
        public const string CargoPadBoardName = "Cargo pad circuit board";
        public const string CargoPadBoardDescKey = "items.parts.circuit_boards.cargo_pad.desc";
        public const string CargoPadBoardDesc = "A machine circuit board for building a cargo delivery pad.";

        public const string EmitterBoardNameKey = "items.parts.circuit_boards.emitter.name";
        public const string EmitterBoardName = "Emitter circuit board";
        public const string EmitterBoardDescKey = "items.parts.circuit_boards.emitter.desc";
        public const string EmitterBoardDesc = "A machine circuit board for building an emitter.";

        public const string SmesBoardNameKey = "items.parts.circuit_boards.smes.name";
        public const string SmesBoardName = "SMES circuit board";
        public const string SmesBoardDescKey = "items.parts.circuit_boards.smes.desc";
        public const string SmesBoardDesc = "A machine circuit board for building an SMES power storage unit.";

        public const string TeslaCoilBoardNameKey = "items.parts.circuit_boards.tesla_coil.name";
        public const string TeslaCoilBoardName = "Tesla coil circuit board";
        public const string TeslaCoilBoardDescKey = "items.parts.circuit_boards.tesla_coil.desc";
        public const string TeslaCoilBoardDesc = "A machine circuit board for building a tesla coil.";

        public const string GroundingRodBoardNameKey = "items.parts.circuit_boards.grounding_rod.name";
        public const string GroundingRodBoardName = "Grounding rod circuit board";
        public const string GroundingRodBoardDescKey = "items.parts.circuit_boards.grounding_rod.desc";
        public const string GroundingRodBoardDesc = "A machine circuit board for building a grounding rod.";

        public const string GibberBoardNameKey = "items.parts.circuit_boards.gibber.name";
        public const string GibberBoardName = "Gibber circuit board";
        public const string GibberBoardDescKey = "items.parts.circuit_boards.gibber.desc";
        public const string GibberBoardDesc = "A machine circuit board for building a gibber.";

        public const string BlenderBoardNameKey = "items.parts.circuit_boards.blender.name";
        public const string BlenderBoardName = "Blender circuit board";
        public const string BlenderBoardDescKey = "items.parts.circuit_boards.blender.desc";
        public const string BlenderBoardDesc = "A machine circuit board for building a kitchen blender.";

        public const string BoozeDispenserBoardNameKey = "items.parts.circuit_boards.booze_dispenser.name";
        public const string BoozeDispenserBoardName = "Booze dispenser circuit board";
        public const string BoozeDispenserBoardDescKey = "items.parts.circuit_boards.booze_dispenser.desc";
        public const string BoozeDispenserBoardDesc = "A machine circuit board for building a booze dispenser.";

        public const string SodaDispenserBoardNameKey = "items.parts.circuit_boards.soda_dispenser.name";
        public const string SodaDispenserBoardName = "Soda dispenser circuit board";
        public const string SodaDispenserBoardDescKey = "items.parts.circuit_boards.soda_dispenser.desc";
        public const string SodaDispenserBoardDesc = "A machine circuit board for building a soda dispenser.";

        public const string ChemicalDispenserBoardNameKey = "items.parts.circuit_boards.chemical_dispenser.name";
        public const string ChemicalDispenserBoardName = "Chem dispenser circuit board";
        public const string ChemicalDispenserBoardDescKey = "items.parts.circuit_boards.chemical_dispenser.desc";
        public const string ChemicalDispenserBoardDesc = "A machine circuit board for building a chem dispenser.";

        public const string ChemicalHeaterBoardNameKey = "items.parts.circuit_boards.chemical_heater.name";
        public const string ChemicalHeaterBoardName = "Chemical heater circuit board";
        public const string ChemicalHeaterBoardDescKey = "items.parts.circuit_boards.chemical_heater.desc";
        public const string ChemicalHeaterBoardDesc = "A machine circuit board for building a chemical heater.";

        public const string ChemMasterBoardNameKey = "items.parts.circuit_boards.chem_master.name";
        public const string ChemMasterBoardName = "ChemMaster circuit board";
        public const string ChemMasterBoardDescKey = "items.parts.circuit_boards.chem_master.desc";
        public const string ChemMasterBoardDesc = "A machine circuit board for building a ChemMaster.";
        public const string BountyPadBoardNameKey = "items.parts.circuit_boards.bounty_pad.name";
        public const string BountyPadBoardName = "Civilian bounty pad circuit board";
        public const string BountyPadBoardDescKey = "items.parts.circuit_boards.bounty_pad.desc";
        public const string BountyPadBoardDesc = "A machine circuit board for building a civilian bounty pad.";
        public const string PhotocopierBoardNameKey = "items.parts.circuit_boards.photocopier.name";
        public const string PhotocopierBoardName = "Photocopier circuit board";
        public const string PhotocopierBoardDescKey = "items.parts.circuit_boards.photocopier.desc";
        public const string PhotocopierBoardDesc = "A machine circuit board for building a photocopier.";

        public const string CryotubeBoardNameKey = "items.parts.circuit_boards.cryotube.name";
        public const string CryotubeBoardName = "Cryotube circuit board";
        public const string CryotubeBoardDescKey = "items.parts.circuit_boards.cryotube.desc";
        public const string CryotubeBoardDesc = "A machine circuit board for building a cryotube.";

        public const string SleeperBoardNameKey = "items.parts.circuit_boards.sleeper.name";
        public const string SleeperBoardName = "Sleeper circuit board";
        public const string SleeperBoardDescKey = "items.parts.circuit_boards.sleeper.desc";
        public const string SleeperBoardDesc = "A machine circuit board for building a sleeper.";

        public const string ManipulatorNameKey = "items.parts.machine_parts.manipulator.name";
        public const string ManipulatorName = "Micro manipulator";
        public const string ManipulatorDescKey = "items.parts.machine_parts.manipulator.desc";
        public const string ManipulatorDesc = "A tiny motorised manipulator used in machine construction.";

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

        private static readonly (string Key, string English)[] Fixed =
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
            (MachineParts, MachinePartsFallback),
            (MachineRunningHint, MachineRunningHintFallback),
            (TableFrameSteelHint, TableFrameSteelHintFallback),
            (TableFrameWoodHint, TableFrameWoodHintFallback),
            (TableDeconstructHint, TableDeconstructHintFallback),
            (SurfaceClutteredHint, SurfaceClutteredHintFallback),
            (WrenchDismantleHint, WrenchDismantleHintFallback),
            (LockerDismantleHint, LockerDismantleHintFallback),
            (LockerNotEmptyHint, LockerNotEmptyHintFallback),
            (LockerBoltedHint, LockerBoltedHintFallback),
            (AssemblyFrameNameKey, AssemblyFrameName),
            (AssemblyFrameDescKey, AssemblyFrameDesc),
            (CargoPadNameKey, CargoPadName),
            (CargoPadDescKey, CargoPadDesc),
            (CellChargerBoardNameKey, CellChargerBoardName),
            (CellChargerBoardDescKey, CellChargerBoardDesc),
            (MicrowaveBoardNameKey, MicrowaveBoardName),
            (MicrowaveBoardDescKey, MicrowaveBoardDesc),
            (JukeboxBoardNameKey, JukeboxBoardName),
            (JukeboxBoardDescKey, JukeboxBoardDesc),
            (PacManGeneratorBoardNameKey, PacManGeneratorBoardName),
            (PacManGeneratorBoardDescKey, PacManGeneratorBoardDesc),
            (CargoPadBoardNameKey, CargoPadBoardName),
            (CargoPadBoardDescKey, CargoPadBoardDesc),
            (EmitterBoardNameKey, EmitterBoardName),
            (EmitterBoardDescKey, EmitterBoardDesc),
            (SmesBoardNameKey, SmesBoardName),
            (SmesBoardDescKey, SmesBoardDesc),
            (TeslaCoilBoardNameKey, TeslaCoilBoardName),
            (TeslaCoilBoardDescKey, TeslaCoilBoardDesc),
            (GroundingRodBoardNameKey, GroundingRodBoardName),
            (GroundingRodBoardDescKey, GroundingRodBoardDesc),
            (GibberBoardNameKey, GibberBoardName),
            (GibberBoardDescKey, GibberBoardDesc),
            (BlenderBoardNameKey, BlenderBoardName),
            (BlenderBoardDescKey, BlenderBoardDesc),
            (BoozeDispenserBoardNameKey, BoozeDispenserBoardName),
            (BoozeDispenserBoardDescKey, BoozeDispenserBoardDesc),
            (SodaDispenserBoardNameKey, SodaDispenserBoardName),
            (SodaDispenserBoardDescKey, SodaDispenserBoardDesc),
            (ChemicalDispenserBoardNameKey, ChemicalDispenserBoardName),
            (ChemicalDispenserBoardDescKey, ChemicalDispenserBoardDesc),
            (ChemicalHeaterBoardNameKey, ChemicalHeaterBoardName),
            (ChemicalHeaterBoardDescKey, ChemicalHeaterBoardDesc),
            (ChemMasterBoardNameKey, ChemMasterBoardName),
            (ChemMasterBoardDescKey, ChemMasterBoardDesc),
            (BountyPadBoardNameKey, BountyPadBoardName),
            (BountyPadBoardDescKey, BountyPadBoardDesc),
            (PhotocopierBoardNameKey, PhotocopierBoardName),
            (PhotocopierBoardDescKey, PhotocopierBoardDesc),
            (CryotubeBoardNameKey, CryotubeBoardName),
            (CryotubeBoardDescKey, CryotubeBoardDesc),
            (SleeperBoardNameKey, SleeperBoardName),
            (SleeperBoardDescKey, SleeperBoardDesc),
            (ManipulatorNameKey, ManipulatorName),
            (ManipulatorDescKey, ManipulatorDesc),
            (CapacitorNameKey, CapacitorName),
            (CapacitorDescKey, CapacitorDesc),
            (WiredRodNameKey, WiredRodName),
            (WiredRodDescKey, WiredRodDesc),
            (MakeshiftSpearNameKey, MakeshiftSpearName),
            (MakeshiftSpearDescKey, MakeshiftSpearDesc),
        };

        public const string RpedNameKey = "items.tools.rped.name";
        public const string RpedName = "Rapid part exchange device";
        public const string RpedDescKey = "items.tools.rped.desc";
        public const string RpedDesc = "A mechanical module that stores, sorts and fits standard machine parts. Use it on a machine with its panel open to swap in better parts.";

        /// <summary>Every examine key, the stock parts' generated ones (<see cref="StockPartNameKey"/>) included.</summary>
        private static (string Key, string English)[] AllKeys;

        /// <summary>Every key and its English. Read on first use: the stock parts come from their prefabs.</summary>
        public static (string Key, string English)[] All => AllKeys ??= BuildAll();

        /// <summary>
        /// A stock part's name key; the four basic parts keep the keys they shipped with. The description key ends in
        /// <c>.desc</c> instead.
        /// </summary>
        public static string StockPartNameKey(string assetName) => StockPartKeyStem(assetName) + ".name";

        public static string StockPartDescKey(string assetName) => StockPartKeyStem(assetName) + ".desc";

        /// <summary>"Advanced capacitor": a stock part's display name with a capital, for its item and examine name.</summary>
        public static string StockPartTitle(string assetName)
        {
            string name = StockPartCatalog.DisplayName(assetName);
            return string.IsNullOrEmpty(name) ? name : char.ToUpperInvariant(name[0]) + name.Substring(1);
        }

        private static string StockPartKeyStem(string assetName)
        {
            System.Text.StringBuilder snake = new();
            foreach (char c in assetName)
            {
                if (char.IsUpper(c) && snake.Length > 0)
                {
                    snake.Append('_');
                }

                snake.Append(char.ToLowerInvariant(c));
            }

            return "items.parts.machine_parts." + snake;
        }

        private static (string Key, string English)[] BuildAll()
        {
            List<(string Key, string English)> all = new(Fixed)
            {
                (RpedNameKey, RpedName),
                (RpedDescKey, RpedDesc),
            };

            foreach (StockPartInfo part in StockPartCatalog.All)
            {
                if (IsGeneratedStockPart(part.AssetName))
                {
                    all.Add((StockPartNameKey(part.AssetName), StockPartTitle(part.AssetName)));
                    all.Add((StockPartDescKey(part.AssetName), part.Description));
                }
            }

            return all.ToArray();
        }

        /// <summary>The parts whose prefab, name and examine text the stock part recipe makes: every grade above 1, and scanning modules.</summary>
        public static bool IsGeneratedStockPart(string assetName) =>
            StockPartCatalog.TryGet(assetName, out StockPartInfo info)
            && info.Family is not (StockPartFamily.PowerCell or StockPartFamily.Megacell)
            && (info.Tier > 1 || info.Family == StockPartFamily.ScanningModule);
    }
}
