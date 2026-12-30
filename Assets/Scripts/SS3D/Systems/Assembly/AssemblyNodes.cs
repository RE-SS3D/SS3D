namespace SS3D.Systems.Assembly
{
    /// <summary>Named nodes in the unified assembly recipe graph (tiles, machine frames, machines, furniture, and items).</summary>
    public static class AssemblyNodes
    {
        // Tile cells & structural states (TileAssemblyHost).
        public const string HullHole = "HullHole";
        public const string BarePlating = "BarePlating";

        /// <summary>Plating, a catwalk or a lattice with nothing over it: where cable is laid.</summary>
        public const string OpenUnderfloor = "OpenUnderfloor";
        public const string ClearFloor = "ClearFloor";
        public const string FloorTurf = "FloorTurf";

        /// <summary>A floor held down by rods: a wrench takes it up, a crowbar doesn't (/tg/ <c>reinforced_floor.dm</c>).</summary>
        public const string ReinforcedFloor = AssemblyNames.ReinforcedFloor;
        public const string Wreckage = "Wreckage";

        /// <summary>A finished wall of any kind, beside the node of its own name.</summary>
        public const string WallFace = "WallFace";
        public const string DamagedPlenum = "DamagedPlenum";
        public const string DamagedStructure = "DamagedStructure";
        public const string SteelGirder = AssemblyNames.Girder;
        public const string SteelGirderPlated = AssemblyNames.GirderPlated;
        public const string SteelWall = AssemblyNames.Wall;
        public const string SteelWindow = AssemblyNames.Window;
        public const string WindowFrame = AssemblyNames.WindowFrame;
        public const string WindowFrameReinforced = AssemblyNames.WindowFrameReinforced;

        // Machine frame stages (stored on FrameAssembly).
        public const string FrameEmpty = "FrameEmpty";
        public const string FrameWired = "FrameWired";
        public const string FrameBoarded = "FrameBoarded";

        // Finished machine teardown host (MachineTeardown).
        public const string MachineFinished = "MachineFinished";

        // Furniture hosts (node matches the furniture prefab's catalog name).
        public const string TableFrameSteel = AssemblyNames.TableFrameSteel;
        public const string TableSteel = AssemblyNames.TableSteel;
        public const string TableGlass = AssemblyNames.TableGlass;
        public const string TableFrameWood = AssemblyNames.TableFrameWood;
        public const string TableWood = AssemblyNames.TableWood;
        public const string TablePoker = AssemblyNames.TablePoker;
        public const string OfficeChair = AssemblyNames.OfficeChair;
        public const string OfficeChairBlue = AssemblyNames.OfficeChairBlue;
        public const string OfficeChairGrey = AssemblyNames.OfficeChairGrey;
        public const string Locker = AssemblyNames.Locker;
        public const string DinnerBooth = AssemblyNames.DinnerBooth;
        public const string ConveyorBelt = AssemblyNames.ConveyorBelt;
        public const string ConveyorLever = AssemblyNames.ConveyorLever;
        public const string DoorButton = AssemblyNames.DoorButton;
        public const string GlassPane = AssemblyNames.GlassPane;

        // Item hosts (node matches the item's own catalog name).
        public const string SteelSheet = AssemblyNames.SteelSheet;
        public const string SteelRod = AssemblyNames.SteelRod;
        public const string WiredRod = AssemblyNames.WiredRod;
        public const string GlassSheet = AssemblyNames.GlassSheet;
        public const string WoodLog = AssemblyNames.WoodLog;
        public const string WoodPlank = AssemblyNames.WoodPlank;
        public const string Bucket = AssemblyNames.Bucket;
    }
}
