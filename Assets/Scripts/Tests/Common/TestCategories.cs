namespace SS3D.Tests
{
    public static class TestCategories
    {
        public const string Prerequisites = "Prerequisites";
        public const string RequiresCompiledBuild = "RequiresCompiledBuild";
        public const string Lifecycle = "Lifecycle";

        /// <summary>Too slow for the agent loop; runs in the nightly (<c>validate.sh --nightly</c>).</summary>
        public const string Nightly = "Nightly";

        /// <summary>Tier 2 scenarios in the test room (ScenarioFixture). Run all with <c>validate.sh --steps scenarios:Scenarios</c>.</summary>
        public const string Scenarios = "Scenarios";

        public const string Medical = "Medical";

        /// <summary>Getting hungry and eating (hunger.md).</summary>
        public const string Hunger = "Hunger";

        /// <summary>The Chemist's machines and what they make, end to end.</summary>
        public const string Chemistry = "Chemistry";

        public const string EvaGear = "EvaGear";

        /// <summary>Meson goggles and the T-ray scanner (fov.md §6a, §6b).</summary>
        public const string Meson = "Meson";

        /// <summary>Fuel generators: fuel, power levels, overheating (electricity.md §2).</summary>
        public const string Generator = "Generator";

        public const string Atmos = "Atmos";

        /// <summary>The handheld gas analyzer (atmospherics.md §4).</summary>
        public const string GasAnalyzer = "GasAnalyzer";

        public const string Access = "Access";

        /// <summary>Reach through walls, doors and wall mounts on real station geometry.</summary>
        public const string Reach = "Reach";

        /// <summary>Console tools for playtest wedges: the disk teleport and the ghost jump.</summary>
        public const string ConsoleTools = "ConsoleTools";

        /// <summary>Atmos reaching a body: critical collapse, ragdoll physics on deck and in space, reclaim while critical.</summary>
        public const string Environment = "Environment";

        /// <summary>Death, ghost and respawn.</summary>
        public const string Respawn = "Respawn";

        /// <summary>A stopped round and a left session leave no state behind (contributor-scale debt E4).</summary>
        public const string Session = "Session";

        public const string Speech = "Speech";

        /// <summary>A Nuclear Emergency round in the test room: operative spawn, detonation and squad-out outcomes.</summary>
        public const string NukeOps = "NukeOps";

        /// <summary>Map Editor effects on the live networked world.</summary>
        public const string MapEditor = "MapEditor";

        /// <summary>Charges going off in the test room: hull, floors and air.</summary>
        public const string Explosives = "Explosives";

        /// <summary>Weapons in a live body's hands: hold pose and aim.</summary>
        public const string Combat = "Combat";

        /// <summary>Repairing and rebuilding hull, floors and walls in the test room.</summary>
        public const string Construction = "Construction";

        /// <summary>Cable laid, cut and read by hand.</summary>
        public const string Cable = "Cable";

        /// <summary>Crops grown, picked and bred in hydroponics trays.</summary>
        public const string Botany = "Botany";

        /// <summary>Machine frames, teardown and hand-assembled items in the test room.</summary>
        public const string Assembly = "Assembly";

        /// <summary>Dragging bodies and furniture in the test room: the rope, the hand, walls and airlocks (M15).</summary>
        public const string Drag = "Drag";

        /// <summary>Climbing onto tables in the test room: the climb, walking on top, glass, shoves (U45).</summary>
        public const string Climb = "Climb";

        /// <summary>A ghost's jump to a player from the ability bar: the roster, the jump, refusals, the bar and its keys.</summary>
        public const string GhostJump = "GhostJump";

        /// <summary>Rebound held keys and the gamepad's right stick, on simulated devices.</summary>
        public const string Controls = "Controls";

        /// <summary>The supermatter engine built in the test room: emitter, crystal, coils, delamination and touch.</summary>
        public const string Supermatter = "Supermatter";

        /// <summary>Disposal units and their pipes: putting in, flushing, riding and coming out.</summary>
        public const string Disposal = "Disposal";

        /// <summary>Shuttles built of tiles: flying, docking, what is aboard and blasts.</summary>
        public const string Shuttles = "Shuttles";

        /// <summary>The emergency shuttle: called, docked, boarded and gone.</summary>
        public const string Evacuation = "Evacuation";

        /// <summary>The APC: its cell, its wires, and what its room does without it.</summary>
        public const string Power = "Power";
    }
}
