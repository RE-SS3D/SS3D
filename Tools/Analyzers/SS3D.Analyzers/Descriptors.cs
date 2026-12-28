using Microsoft.CodeAnalysis;

namespace SS3D.Analyzers
{
    /// <summary>Every SS3D rule is an error: the gate has no warning tier (analyzer gate plan, Decision 1).</summary>
    internal static class Descriptors
    {
        private const string Category = "SS3D";
        private const string HelpBase = "https://github.com/RE-SS3D/SS3D/blob/develop/Documents/architecture/systems/analyzer-gate.md#";

        public static readonly DiagnosticDescriptor SubSystemNullPropagation = new(
            "SS3D0001",
            "Don't use ?. on SubSystems.Get<T>()",
            "'?.' on SubSystems.Get<{0}>() hides a missing subsystem after logging an error; use GetOrNull<{0}>() where a miss is expected, else resolve it once and check it",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "Get<T>() logs an error on a miss, so a following ?. says the miss is both a bug and expected. Where a miss is expected, GetOrNull<T>()?. is the idiom; otherwise resolve the subsystem into a local and branch on it.",
            helpLinkUri: HelpBase + "ss3d0001");

        public static readonly DiagnosticDescriptor MissingAuthorityCheck = new(
            "SS3D0002",
            "Open ServerRpc needs [AuthorityCheck]",
            "ServerRpc '{0}' {1}; name its server-side check with [AuthorityCheck(AuthorityKind.…, \"…\")]",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "A ServerRpc that any client may call, or that takes a position, rotation or object from the client, must say how the server protects it (tech-debt guardrail G1).",
            helpLinkUri: HelpBase + "ss3d0002");

        public static readonly DiagnosticDescriptor FindObject = new(
            "SS3D0003",
            "Don't search the scene for objects",
            "'{0}' searches the whole scene; use SceneRegistry<T>, a SubSystem, or a serialized reference",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "Scene-wide searches are slow, order-dependent and invisible in the prefab (TECH_DEBT §1.12).",
            helpLinkUri: HelpBase + "ss3d0003");

        public static readonly DiagnosticDescriptor LegacyUi = new(
            "SS3D0004",
            "Don't use uGUI or TextMeshPro",
            "'{0}' is uGUI/TextMeshPro; new UI is UI Toolkit",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "uGUI and TMP are a condemned surface: new UI is built with UI Toolkit (AGENTS.md).",
            helpLinkUri: HelpBase + "ss3d0004");

        public static readonly DiagnosticDescriptor Naming = new(
            "SS3D0005",
            "Name follows the SS3D convention",
            "{0} '{1}' should be {2}",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "Private instance fields are _camelCase (unless [SerializeField]); private static fields, private constants and events are PascalCase.",
            helpLinkUri: HelpBase + "ss3d0005");

        public static readonly DiagnosticDescriptor BodyChannel = new(
            "SS3D0006",
            "Body state goes through the body timeline",
            "'{0}' {1} on a body component; send body state on the body's timeline instead",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "A humanoid body replicates its state through one tick-stamped timeline; a SyncVar, NetworkTransform or NetworkAnimator on body code is a second channel with its own clock (body network state, Decision 1).",
            helpLinkUri: HelpBase + "ss3d0006");

        public static readonly DiagnosticDescriptor FishNet3 = new(
            "SS3D0007",
            "No FishNet 3 patterns",
            "{0} is FishNet 3; use {1}",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "The project is on FishNet 4. Code written from FishNet 3 examples or docs is turned to the 4.x API rather than shimmed (body network state, Decision 12).",
            helpLinkUri: HelpBase + "ss3d0007");

        public static readonly DiagnosticDescriptor CoimbraPlayerLoopEvent = new(
            "SS3D0008",
            "Don't use Coimbra's async player-loop events",
            "'{0}' never fires in a release build; use a UniTask IPlayerLoopItem (PlayerLoopHelper.AddAction), or Coimbra's UpdateEvent, LateUpdateEvent or FixedUpdateEvent",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "Coimbra starts the loops behind these events from Actor.Start, which it compiles only with UNITY_ASSERTIONS: they fire in the editor and development builds only. v0.22's owner root draw hung on PreLateUpdateEvent, and running bodies snapped to idle in release builds.",
            helpLinkUri: HelpBase + "ss3d0008");

        public static readonly DiagnosticDescriptor SingleWriter = new(
            "SS3D0009",
            "State with one owner is written only by its owner",
            "'{0}' has a single writer, and {1} isn't one of them ({2}); ask the owner to change it",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "State with one owner combines every request in one place; a second writer brings back the arrival-order and leftover-state bugs the owner removed (contributor-scale debt A6).",
            helpLinkUri: HelpBase + "ss3d0009");

        public static readonly DiagnosticDescriptor ReagentId = new(
            "SS3D0010",
            "Reagents go by index at runtime",
            "'{0}' finds a reagent by its string id; pass its registry index (ushort), resolved once where the id is read: a save, authored data at load, a console command or the handshake, marked [ReagentIdBoundary]",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "Every reservoir and message names a reagent by its ushort registry index; string ids are for authoring and saves (matter model, Decision 60 (3)). A lookup by name in gameplay code is a dictionary walk on a hot path and a string waiting to reach the wire.",
            helpLinkUri: HelpBase + "ss3d0010");

        public static readonly DiagnosticDescriptor MatterReservoir = new(
            "SS3D0011",
            "Matter stays in reservoirs",
            "{0}",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "Matter lives in reservoirs marked [MatterReservoir] and moves between them only through the exchange ledger (matter model, Decisions 72, 81). A mix held elsewhere, a writable view handed out, or an unmarked mutator would let a new system create or lose matter beside the ledger.",
            helpLinkUri: HelpBase + "ss3d0011");
    

        public static readonly DiagnosticDescriptor QolAttribute = new(
            "SS3D0012",
            "Don't use FishNet's [Server] or [Client]",
            "[{0}] does nothing in Standalone and Server builds (DISABLE_QOL_ATTRIBUTES); guard in code with {1}",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "FishNet's QOL attributes are compiled out of SS3D's player and server builds, so a method carrying one reads as guarded and isn't (TECH_DEBT §1.42, contributor-scale debt L2).",
            helpLinkUri: HelpBase + "ss3d0012");

        public static readonly DiagnosticDescriptor MutableStatic = new(
            "SS3D0013",
            "No new mutable static state",
            "Static {0} '{1}' is mutable and outlives the session; keep the state on an instance a session owns (a SubSystem or component), make it readonly or const, or declare its lifetime ([SessionScoped], [RoundScoped] or [ProcessScoped(reason)]) and reset it with [SessionReset]",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "Static state survives Leave and the next round, so each one needs its own reset; missed resets are a recurring bug class (TECH_DEBT §1.34, contributor-scale debt E2).",
            helpLinkUri: HelpBase + "ss3d0013");

        public static readonly DiagnosticDescriptor UiStyleLiteral = new(
            "SS3D0014",
            "UI colours and font sizes come from USS tokens",
            "'{0}' sets a colour or font size from C#; toggle a USS class that uses the --ui-* tokens instead",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "Colours and type sizes set in C# bypass the token sheet, so the UI drifts and can't be restyled in one place (TECH_DEBT §1.45, contributor-scale debt N1).",
            helpLinkUri: HelpBase + "ss3d0014");

        public static readonly DiagnosticDescriptor StaticCollectionMutated = new(
            "SS3D0015",
            "A static collection is filled only in its initializer",
            "'{0}' is a static readonly collection changed outside its initializer ('{1}'); declare its lifetime ([SessionScoped], [RoundScoped] or [ProcessScoped(reason)]) and reset it with [SessionReset], or keep it on an instance a session owns",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "readonly stops reassignment, not mutation: a static list or dictionary filled at run time outlives the session like any mutable static (contributor-scale debt E2, E-20). Immutable lookup tables built in a static constructor or initializer are fine.",
            helpLinkUri: HelpBase + "ss3d0015");

        public static readonly DiagnosticDescriptor ReadBeforeStart = new(
            "SS3D0016",
            "A subsystem's public API reads only what OnAwake set",
            "'{0}' is assigned in {1} and read by public '{2}'; assign it in OnAwake, before the subsystem registers, so a caller that finds the subsystem never sees it unset",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "SubSystems.Register runs in OnAwake, so another component can call a subsystem before its Start: whatever the public API reads must be set in OnAwake (contributor-scale debt E-23, E-27; the TileSubSystem.Loader case, 1cae3c1aa).",
            helpLinkUri: HelpBase + "ss3d0016");

        public static readonly DiagnosticDescriptor StaticCellKey = new(
            "SS3D0017",
            "A static registry of tiles is a CellMap",
            "Static '{0}' is keyed by {1}; use {2}, whose key says which map the cell is on, or mark a grid that isn't tiles with [NotTileKeyed(\"which grid\")]",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "A bare grid cell doesn't say which map it is on, so the same cell of two maps would share an entry. CellMap<T> is keyed by TileCoord and is the one shape for a static registry of tiles (TECH_DEBT §1.39, contributor-scale debt E-34).",
            helpLinkUri: HelpBase + "ss3d0017");

        public static readonly DiagnosticDescriptor ScreenPoint = new(
            "SS3D0018",
            "Hang UI on the world through ScreenProjector",
            "'{0}' reads a world point's place on screen at any time in the frame; register with ScreenProjector.EachFrame and use the projector it hands you, so the UI doesn't shake as bodies and the camera move",
            Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            description: "Bodies are drawn in PreLateUpdate and the camera moves in LateUpdate, so UI placed in Update is a step behind both and shakes (the speech chips, the progress ring). ScreenProjector is handed out only after them.",
            helpLinkUri: HelpBase + "ss3d0018");
    }
}
