using System.Collections.Generic;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Machine circuit boards and the stock parts each needs in a wired frame (construction.md §9a).
    /// Part lists copy /tg/station's <c>req_components</c> in
    /// <c>code/game/objects/items/circuitboards/machines/machine_circuitboards.dm</c>; /tg/'s servo (it was the manipulator) is
    /// <see cref="AssemblyNames.Manipulator"/> and its SMES battery is the <see cref="AssemblyNames.Megacell"/>.
    /// </summary>
    public static class AssemblyMachineBoards
    {
        public static readonly IReadOnlyList<AssemblyBoardRecipe> All = new[]
        {
            LooseBoard(AssemblyNames.CellChargerBoard, AssemblyNames.PowerCellCharger, "cell charger",
                (AssemblyNames.Capacitor, 1)),
            LooseBoard(AssemblyNames.MicrowaveBoard, AssemblyNames.Microwave, "microwave",
                (AssemblyNames.MicroLaser, 1),
                (AssemblyNames.MatterBin, 1),
                (AssemblyNames.Capacitor, 1),
                (AssemblyNames.ElectricalCable, 2),
                (AssemblyNames.GlassSheet, 2)),
            Board(AssemblyNames.JukeboxBoard, AssemblyNames.JukeboxBlueGreen, "jukebox",
                (AssemblyNames.Capacitor, 1),
                (AssemblyNames.MicroLaser, 1),
                (AssemblyNames.ElectricalCable, 2),
                (AssemblyNames.GlassSheet, 1)),
            LooseBoard(AssemblyNames.PacManGeneratorBoard, AssemblyNames.PacManGenerator, "PACMAN generator",
                (AssemblyNames.ElectricalCable, 5),
                (AssemblyNames.SteelSheet, 5)),
            Board(AssemblyNames.CargoPadBoard, AssemblyNames.CargoPad, "cargo pad",
                (AssemblyNames.MatterBin, 1),
                (AssemblyNames.MicroLaser, 1),
                (AssemblyNames.Capacitor, 1),
                (AssemblyNames.ElectricalCable, 2)),

            // /tg/'s takes a card reader too, which there is none of here.
            Board(AssemblyNames.BountyPadBoard, AssemblyNames.BountyPad, "civilian bounty pad",
                (AssemblyNames.ScanningModule, 1),
                (AssemblyNames.MicroLaser, 1)),

            // Engineering
            LooseBoard(AssemblyNames.EmitterBoard, AssemblyNames.Emitter, "emitter",
                (AssemblyNames.MicroLaser, 1),
                (AssemblyNames.Manipulator, 1)),
            Board(AssemblyNames.SmesBoard, AssemblyNames.Smes, "SMES",
                (AssemblyNames.ElectricalCable, 5),
                (AssemblyNames.Megacell, 5),
                (AssemblyNames.Capacitor, 1)),
            LooseBoard(AssemblyNames.TeslaCoilBoard, AssemblyNames.TeslaCoil, "tesla coil",
                (AssemblyNames.Capacitor, 1)),
            LooseBoard(AssemblyNames.GroundingRodBoard, AssemblyNames.GroundingRod, "grounding rod",
                (AssemblyNames.Capacitor, 1)),

            // Service: /tg/'s All-In-One Grinder is our blender; the booze and soda dispensers share the chem dispenser's parts.
            Board(AssemblyNames.GibberBoard, AssemblyNames.Gibber, "gibber",
                (AssemblyNames.MatterBin, 1),
                (AssemblyNames.Manipulator, 1)),
            LooseBoard(AssemblyNames.BlenderBoard, AssemblyNames.Blender, "blender",
                (AssemblyNames.Manipulator, 1),
                (AssemblyNames.MatterBin, 1)),
            LooseBoard(AssemblyNames.BoozeDispenserBoard, AssemblyNames.BoozeDispenser, "booze dispenser",
                (AssemblyNames.MatterBin, 2),
                (AssemblyNames.Capacitor, 1),
                (AssemblyNames.Manipulator, 1),
                (AssemblyNames.GlassSheet, 1),
                (AssemblyNames.PowerCell, 1)),
            LooseBoard(AssemblyNames.SodaDispenserBoard, AssemblyNames.SodaDispenser, "soda dispenser",
                (AssemblyNames.MatterBin, 2),
                (AssemblyNames.Capacitor, 1),
                (AssemblyNames.Manipulator, 1),
                (AssemblyNames.GlassSheet, 1),
                (AssemblyNames.PowerCell, 1)),

            // Office
            Board(AssemblyNames.PhotocopierBoard, AssemblyNames.Photocopier, "photocopier",
                (AssemblyNames.ScanningModule, 1),
                (AssemblyNames.MicroLaser, 1),
                (AssemblyNames.MatterBin, 1)),

            // Medical
            Board(AssemblyNames.ChemicalDispenserBoard, AssemblyNames.ChemicalDispenser, "chem dispenser",
                (AssemblyNames.MatterBin, 2),
                (AssemblyNames.Capacitor, 1),
                (AssemblyNames.Manipulator, 1),
                (AssemblyNames.GlassSheet, 1),
                (AssemblyNames.PowerCell, 1)),
            Board(AssemblyNames.ChemicalHeaterBoard, AssemblyNames.ChemicalHeater, "chemical heater",
                (AssemblyNames.MicroLaser, 1),
                (AssemblyNames.GlassSheet, 1)),
            Board(AssemblyNames.ChemMasterBoard, AssemblyNames.ChemMaster, "ChemMaster",
                (AssemblyNames.Beaker, 2),
                (AssemblyNames.Manipulator, 1),
                (AssemblyNames.GlassSheet, 1)),
            Board(AssemblyNames.CryotubeBoard, AssemblyNames.Cryotube, "cryotube",
                (AssemblyNames.MatterBin, 1),
                (AssemblyNames.ElectricalCable, 1),
                (AssemblyNames.GlassSheet, 4)),
            Board(AssemblyNames.SleeperBoard, AssemblyNames.Sleeper, "sleeper",
                (AssemblyNames.MatterBin, 1),
                (AssemblyNames.Manipulator, 1),
                (AssemblyNames.ElectricalCable, 1),
                (AssemblyNames.GlassSheet, 2)),
        };

        // /tg/'s needs_anchored = FALSE. Its gibber and chem dispenser are too, but ours have no floor bolts yet, so they
        // can only come out bolted, and need a bolted frame.
        private static AssemblyBoardRecipe LooseBoard(string boardAssetName, string machineAssetName, string displayName,
            params (string AssetName, int Count)[] parts) =>
            Board(boardAssetName, machineAssetName, displayName, finishesLoose: true, parts);

        private static AssemblyBoardRecipe Board(string boardAssetName, string machineAssetName, string displayName,
            params (string AssetName, int Count)[] parts) =>
            Board(boardAssetName, machineAssetName, displayName, finishesLoose: false, parts);

        private static AssemblyBoardRecipe Board(string boardAssetName, string machineAssetName, string displayName,
            bool finishesLoose, (string AssetName, int Count)[] parts)
        {
            AssemblyPartRequirement[] requirements = new AssemblyPartRequirement[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                requirements[i] = new AssemblyPartRequirement(parts[i].AssetName, parts[i].Count);
            }

            return new AssemblyBoardRecipe
            {
                BoardAssetName = boardAssetName,
                MachineAssetName = machineAssetName,
                DisplayName = displayName,
                Parts = requirements,
                FinishesLoose = finishesLoose,
            };
        }
    }
}
