#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Declarative description of one furniture variant within a <see cref="FurnitureFamilySpec"/>.
    /// Cosmetic variants only need an identifier suffix, asset name, display label, and prefab path;
    /// functional or restricted variants can override costs, timings, returns, or mark <see cref="DeconstructOnly"/>.
    /// </summary>
    public sealed class FurnitureVariantSpec
    {
        public string IdSuffix { get; }
        public string AssetName { get; }
        public string DisplayName { get; }
        public string PrefabPath { get; }
        public IReadOnlyList<RadialCategorySegment> CategoryOverride { get; }
        public int? BuildCountOverride { get; }
        public string ReturnMaterialOverride { get; }
        public int? ReturnCountOverride { get; }
        public float? DismantleSecondsOverride { get; }
        public bool DeconstructOnly { get; }
        public string DeconstructOnlyReason { get; }

        public FurnitureVariantSpec(
            string idSuffix,
            string assetName,
            string displayName,
            string prefabPath,
            IReadOnlyList<RadialCategorySegment> categoryOverride = null,
            int? buildCountOverride = null,
            string returnMaterialOverride = null,
            int? returnCountOverride = null,
            float? dismantleSecondsOverride = null,
            bool deconstructOnly = false,
            string deconstructOnlyReason = null)
        {
            IdSuffix = idSuffix;
            AssetName = assetName;
            DisplayName = displayName;
            PrefabPath = prefabPath;
            CategoryOverride = categoryOverride;
            BuildCountOverride = buildCountOverride;
            ReturnMaterialOverride = returnMaterialOverride;
            ReturnCountOverride = returnCountOverride;
            DismantleSecondsOverride = dismantleSecondsOverride;
            DeconstructOnly = deconstructOnly;
            DeconstructOnlyReason = deconstructOnlyReason ?? string.Empty;
        }
    }

    /// <summary>
    /// Declarative recipe family for freestanding furniture variants sharing construction and deconstruction
    /// mechanics. Expands directly into standard <see cref="AssemblyStepRule"/> entries in <see cref="AssemblyRecipes.Steps"/>
    /// with deterministic interaction identifiers and priorities — no second recipe engine.
    /// </summary>
    public sealed class FurnitureFamilySpec
    {
        public string FamilyId { get; init; }
        public string BuildIdPrefix { get; init; } = "AssemblyBuild";
        public string DismantleIdPrefix { get; init; } = "AssemblyDismantle";
        public string DismantleVerb { get; init; }
        public string BuildMaterial { get; init; }
        public int BuildCount { get; init; }
        public float BuildSeconds { get; init; }
        public AssemblyToolKind DismantleTool { get; init; }
        public float DismantleSeconds { get; init; }
        public string ReturnMaterial { get; init; }
        public int ReturnCount { get; init; }
        public bool RequiresOpen { get; init; }
        public bool RequiresUnlocked { get; init; }
        public bool RequiresEmptyStorage { get; init; }
        public bool RequiresUnanchored { get; init; }
        public bool UsesWorkCue { get; init; }
        public bool CheckSurfaceClutter { get; init; }
        public bool UsesLockerExamineHints { get; init; }
        public string ExamineHintKey { get; init; }
        public string ExamineHintFallback { get; init; }
        public int BaseBuildPriority { get; init; }
        public IReadOnlyList<RadialCategorySegment> CategoryPath { get; init; }
        public IReadOnlyList<FurnitureVariantSpec> Variants { get; init; }
    }

    /// <summary>Documents a furniture prefab explicitly excluded from assembly/deconstruction and its blocker.</summary>
    public sealed class ExcludedFurnitureVariant
    {
        public string AssetName { get; }
        public string PrefabPath { get; }
        public string Reason { get; }

        public ExcludedFurnitureVariant(string assetName, string prefabPath, string reason)
        {
            AssetName = assetName;
            PrefabPath = prefabPath;
            Reason = reason;
        }
    }

    /// <summary>
    /// Single declarative registry of all freestanding furniture families, their cosmetic and functional variants,
    /// and explicitly excluded furniture variants. Adding a new cosmetic variant is a single row here:
    /// <see cref="ExpandSteps"/> generates its build and dismantle rules, and <c>AssemblyFurnitureRecipe</c> wires
    /// <see cref="FurnitureAssembly"/> onto its prefab automatically.
    /// </summary>
    public static class AssemblyFurnitureFamilies
    {
        private const string SeatsFolder = "Assets/Content/WorldObjects/Furniture/Generic/Seats/";
        private const string OfficeChairsFolder = SeatsFolder + "Chairs/Office/";
        private const string PlasticChairsFolder = SeatsFolder + "Chairs/Plastic/";
        private const string LockersFolder = "Assets/Content/WorldObjects/Furniture/Storage/Lockers/";
        private const string MachinesKitchenFolder = "Assets/Content/WorldObjects/Furniture/Machines/Kitchen/";

        private const string SecureLockerBlocker =
            "Lockable/departmental locker requires ID-lock electronics and access configuration not yet implemented; ordinary steel must not grant privileged access locks.";
        private const string ReinforcedLockerBlocker =
            "Reinforced lockable locker requires ID-lock electronics and reinforced casing assembly not yet implemented; deconstructible when unlocked, open, empty, and unbolted.";
        private const string PackedLockerBlocker =
            "A job's own closet, known by the kit it comes with; a built locker is empty, so a plain wardrobe does the same.";
        private const string SyndicateLockerBlocker =
            "Antagonist Syndicate locker is not craftable by standard crew from steel sheets; deconstructible when open, empty, and unbolted.";

        public static readonly IReadOnlyList<FurnitureFamilySpec> Families = new[]
        {
            // Office chairs (/tg/ chair.dm: 5 steel sheets -> chair; wrench -> 5 steel sheets).
            new FurnitureFamilySpec
            {
                FamilyId = "OfficeChairs",
                DismantleVerb = "Dismantle chair",
                BuildMaterial = AssemblyNames.SteelSheet,
                BuildCount = 5,
                BuildSeconds = 2f,
                DismantleTool = AssemblyToolKind.Wrench,
                DismantleSeconds = 2f,
                ReturnMaterial = AssemblyNames.SteelSheet,
                ReturnCount = 5,
                ExamineHintKey = AssemblyExamineKeys.WrenchDismantleHint,
                ExamineHintFallback = AssemblyExamineKeys.WrenchDismantleHintFallback,
                BaseBuildPriority = 33,
                CategoryPath = AssemblyRadialCategories.BuildFurnitureOfficeChairs,
                Variants = new[]
                {
                    new FurnitureVariantSpec("OfficeChair", AssemblyNames.OfficeChair, "Standard", OfficeChairsFolder + "OfficeChair.prefab"),
                    new FurnitureVariantSpec("OfficeChairBlue", AssemblyNames.OfficeChairBlue, "Blue", OfficeChairsFolder + "OfficeChairBlue.prefab"),
                    new FurnitureVariantSpec("OfficeChairGrey", AssemblyNames.OfficeChairGrey, "Grey", OfficeChairsFolder + "OfficeChairGrey.prefab"),
                },
            },

            // Dinner booth (SS3D seat furniture: 2 steel sheets -> booth; wrench -> 2 steel sheets).
            new FurnitureFamilySpec
            {
                FamilyId = "DinnerBooth",
                DismantleVerb = "Dismantle booth",
                BuildMaterial = AssemblyNames.SteelSheet,
                BuildCount = 2,
                BuildSeconds = 2f,
                DismantleTool = AssemblyToolKind.Wrench,
                DismantleSeconds = 2f,
                ReturnMaterial = AssemblyNames.SteelSheet,
                ReturnCount = 2,
                ExamineHintKey = AssemblyExamineKeys.WrenchDismantleHint,
                ExamineHintFallback = AssemblyExamineKeys.WrenchDismantleHintFallback,
                BaseBuildPriority = 30,
                CategoryPath = AssemblyRadialCategories.BuildFurnitureSeating,
                Variants = new[]
                {
                    new FurnitureVariantSpec("DinnerBooth", AssemblyNames.DinnerBooth, "Dinner booth", SeatsFolder + "DinnerBooth.prefab"),
                },
            },

            // Lockers: standard, 10 colored wardrobes, 8 non-secure utility closets (build + weld apart),
            // plus all 29 secure/departmental/reinforced/syndicate lockers (weld apart when unlocked/open/empty/unbolted).
            new FurnitureFamilySpec
            {
                FamilyId = "Lockers",
                DismantleVerb = "Weld apart",
                BuildMaterial = AssemblyNames.SteelSheet,
                BuildCount = 2,
                BuildSeconds = 1.5f,
                DismantleTool = AssemblyToolKind.Welder,
                DismantleSeconds = 4f,
                ReturnMaterial = AssemblyNames.SteelSheet,
                ReturnCount = 2,
                RequiresOpen = true,
                RequiresUnlocked = true,
                RequiresEmptyStorage = true,
                RequiresUnanchored = true,
                UsesWorkCue = true,
                UsesLockerExamineHints = true,
                BaseBuildPriority = 29,
                CategoryPath = AssemblyRadialCategories.BuildFurnitureLockers,
                Variants = new[]
                {
                    // Standard locker.
                    new FurnitureVariantSpec("Locker", AssemblyNames.Locker, "Standard", LockersFolder + "Locker.prefab",
                        AssemblyRadialCategories.BuildFurnitureLockers),

                    // Cosmetic wardrobe variants (Classic — 5 choices).
                    new FurnitureVariantSpec("LockerWardrobeBlack", "LockerWardrobeBlack", "Black", LockersFolder + "LockerWardrobeBlack.prefab",
                        AssemblyRadialCategories.BuildFurnitureWardrobesClassic),
                    new FurnitureVariantSpec("LockerWardrobeGrey", "LockerWardrobeGrey", "Grey", LockersFolder + "LockerWardrobeGrey.prefab",
                        AssemblyRadialCategories.BuildFurnitureWardrobesClassic),
                    new FurnitureVariantSpec("LockerWardrobeWhite", "LockerWardrobeWhite", "White", LockersFolder + "LockerWardrobeWhite.prefab",
                        AssemblyRadialCategories.BuildFurnitureWardrobesClassic),
                    new FurnitureVariantSpec("LockerWardrobeBlue", "LockerWardrobeBlue", "Blue", LockersFolder + "LockerWardrobeBlue.prefab",
                        AssemblyRadialCategories.BuildFurnitureWardrobesClassic),
                    new FurnitureVariantSpec("LockerWardrobeRed", "LockerWardrobeRed", "Red", LockersFolder + "LockerWardrobeRed.prefab",
                        AssemblyRadialCategories.BuildFurnitureWardrobesClassic),

                    // Cosmetic wardrobe variants (Bright — 5 choices).
                    new FurnitureVariantSpec("LockerWardrobeGreen", "LockerWardrobeGreen", "Green", LockersFolder + "LockerWardrobeGreen.prefab",
                        AssemblyRadialCategories.BuildFurnitureWardrobesBright),
                    new FurnitureVariantSpec("LockerWardrobeOrange", "LockerWardrobeOrange", "Orange", LockersFolder + "LockerWardrobeOrange.prefab",
                        AssemblyRadialCategories.BuildFurnitureWardrobesBright),
                    new FurnitureVariantSpec("LockerWardrobePurple", "LockerWardrobePurple", "Purple", LockersFolder + "LockerWardrobePurple.prefab",
                        AssemblyRadialCategories.BuildFurnitureWardrobesBright),
                    new FurnitureVariantSpec("LockerWardrobeYellow", "LockerWardrobeYellow", "Yellow", LockersFolder + "LockerWardrobeYellow.prefab",
                        AssemblyRadialCategories.BuildFurnitureWardrobesBright),
                    new FurnitureVariantSpec("LockerWardrobeRainbow", "LockerWardrobeRainbow", "Rainbow", LockersFolder + "LockerWardrobeRainbow.prefab",
                        AssemblyRadialCategories.BuildFurnitureWardrobesBright),

                    // Non-secure utility closets (Hazard — 4 choices, lockable = false; a built one comes without its preset contents).
                    new FurnitureVariantSpec("LockerBiohazard", "LockerBiohazard", "Biohazard", LockersFolder + "LockerBiohazard.prefab",
                        AssemblyRadialCategories.BuildFurnitureUtilityHazard),
                    new FurnitureVariantSpec("LockerFire", "LockerFire", "Fire", LockersFolder + "LockerFire.prefab",
                        AssemblyRadialCategories.BuildFurnitureUtilityHazard),
                    new FurnitureVariantSpec("LockerOxygen", "LockerOxygen", "Oxygen", LockersFolder + "LockerOxygen.prefab",
                        AssemblyRadialCategories.BuildFurnitureUtilityHazard),
                    new FurnitureVariantSpec("LockerRadiation", "LockerRadiation", "Radiation", LockersFolder + "LockerRadiation.prefab",
                        AssemblyRadialCategories.BuildFurnitureUtilityHazard),

                    // Non-secure utility closets (General — 4 choices, lockable = false; a built one comes without its preset contents).
                    new FurnitureVariantSpec("LockerTools", "LockerTools", "Tools", LockersFolder + "LockerTools.prefab",
                        AssemblyRadialCategories.BuildFurnitureUtilityGeneral),
                    new FurnitureVariantSpec("LockerFreezer", "LockerFreezer", "Freezer", LockersFolder + "LockerFreezer.prefab",
                        AssemblyRadialCategories.BuildFurnitureUtilityGeneral),
                    new FurnitureVariantSpec("LockerCustodial", "LockerCustodial", "Custodial closet", LockersFolder + "LockerCustodial.prefab",
                        deconstructOnly: true, deconstructOnlyReason: PackedLockerBlocker),
                    new FurnitureVariantSpec("LockerClown", "LockerClown", "Clown", LockersFolder + "LockerClown.prefab",
                        AssemblyRadialCategories.BuildFurnitureUtilityGeneral),
                    new FurnitureVariantSpec("LockerMime", "LockerMime", "Mime", LockersFolder + "LockerMime.prefab",
                        AssemblyRadialCategories.BuildFurnitureUtilityGeneral),

                    // Restricted, secure, departmental, and reinforced lockers: deconstructible only.
                    new FurnitureVariantSpec("LockerSyndicate", "LockerSyndicate", "Syndicate locker", LockersFolder + "LockerSyndicate.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SyndicateLockerBlocker),
                    new FurnitureVariantSpec("LockerSecure", "LockerSecure", "Secure locker", LockersFolder + "LockerSecure.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("SecurityLocker", "SecurityLocker", "Security locker", LockersFolder + "SecurityLocker.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerReinforced", "LockerReinforced", "Reinforced locker", LockersFolder + "LockerReinforced.prefab",
                        returnMaterialOverride: AssemblyNames.SteelReinforcedSheet, returnCountOverride: 2, dismantleSecondsOverride: 6f,
                        deconstructOnly: true, deconstructOnlyReason: ReinforcedLockerBlocker),
                    new FurnitureVariantSpec("LockerFreezerReinforced", "LockerFreezerReinforced", "Reinforced freezer", LockersFolder + "LockerFreezerReinforced.prefab",
                        returnMaterialOverride: AssemblyNames.SteelReinforcedSheet, returnCountOverride: 2, dismantleSecondsOverride: 6f,
                        deconstructOnly: true, deconstructOnlyReason: ReinforcedLockerBlocker),
                    new FurnitureVariantSpec("LockerArmory", "LockerArmory", "Armory locker", LockersFolder + "LockerArmory.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerAtmospherics", "LockerAtmospherics", "Atmospherics locker", LockersFolder + "LockerAtmospherics.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerBiohazardCustodial", "LockerBiohazardCustodial", "Custodial biohazard locker", LockersFolder + "LockerBiohazardCustodial.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerBiohazardScience", "LockerBiohazardScience", "Science biohazard locker", LockersFolder + "LockerBiohazardScience.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerBiohazardSecurity", "LockerBiohazardSecurity", "Security biohazard locker", LockersFolder + "LockerBiohazardSecurity.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerBiohazardVirology", "LockerBiohazardVirology", "Virology biohazard locker", LockersFolder + "LockerBiohazardVirology.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerBomb", "LockerBomb", "Bomb suit locker", LockersFolder + "LockerBomb.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerCargo", "LockerCargo", "Cargo locker", LockersFolder + "LockerCargo.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerCE", "LockerCE", "Chief Engineer locker", LockersFolder + "LockerCE.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerChemistry", "LockerChemistry", "Chemistry locker", LockersFolder + "LockerChemistry.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerCMO", "LockerCMO", "Chief Medical Officer locker", LockersFolder + "LockerCMO.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerEngineering", "LockerEngineering", "Engineering locker", LockersFolder + "LockerEngineering.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerEngineeringElectrical", "LockerEngineeringElectrical", "Electrical locker", LockersFolder + "LockerEngineeringElectrical.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerEngineeringWelding", "LockerEngineeringWelding", "Welding locker", LockersFolder + "LockerEngineeringWelding.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerEvidence", "LockerEvidence", "Evidence locker", LockersFolder + "LockerEvidence.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerGenetics", "LockerGenetics", "Genetics locker", LockersFolder + "LockerGenetics.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerHOS", "LockerHOS", "Head of Security locker", LockersFolder + "LockerHOS.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerMedical", "LockerMedical", "Medical locker", LockersFolder + "LockerMedical.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerMining", "LockerMining", "Mining locker", LockersFolder + "LockerMining.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerQM", "LockerQM", "Quartermaster locker", LockersFolder + "LockerQM.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerRD", "LockerRD", "Research Director locker", LockersFolder + "LockerRD.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerRobotics", "LockerRobotics", "Robotics locker", LockersFolder + "LockerRobotics.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerScience", "LockerScience", "Science locker", LockersFolder + "LockerScience.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerSurgery", "LockerSurgery", "Surgery locker", LockersFolder + "LockerSurgery.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerVirology", "LockerVirology", "Virology locker", LockersFolder + "LockerVirology.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                    new FurnitureVariantSpec("LockerWarden", "LockerWarden", "Warden locker", LockersFolder + "LockerWarden.prefab",
                        deconstructOnly: true, deconstructOnlyReason: SecureLockerBlocker),
                },
            },
        };

        /// <summary>
        /// Explicitly audited furniture prefabs in supported families that are excluded from construction/deconstruction
        /// until their documented blockers are resolved. Checked by EditMode completeness audit tests.
        /// </summary>
        public static readonly IReadOnlyList<ExcludedFurnitureVariant> ExcludedVariants = new[]
        {
            new ExcludedFurnitureVariant("PlasticChair", PlasticChairsFolder + "PlasticChair.prefab",
                "No plastic sheet material exists in SS3D (and PlasticChair lacks sitting behaviour); steel is intentionally not substituted."),
            new ExcludedFurnitureVariant("PlasticChairBlue", PlasticChairsFolder + "PlasticChairBlue.prefab",
                "No plastic sheet material exists in SS3D (and PlasticChairBlue lacks sitting behaviour); steel is intentionally not substituted."),
            new ExcludedFurnitureVariant("PlasticChairGrey", PlasticChairsFolder + "PlasticChairGrey.prefab",
                "No plastic sheet material exists in SS3D (and PlasticChairGrey lacks sitting behaviour); steel is intentionally not substituted."),
            new ExcludedFurnitureVariant("ShuttleSeat", SeatsFolder + "ShuttleSeat.prefab",
                "/tg/ builds shuttle seats from titanium, which SS3D doesn't have; steel is intentionally not substituted."),
            new ExcludedFurnitureVariant("ShuttleSeatCommand", SeatsFolder + "ShuttleSeatCommand.prefab",
                "/tg/ builds shuttle seats from titanium, which SS3D doesn't have; steel is intentionally not substituted."),
            new ExcludedFurnitureVariant("TableBoozeDispenser", MachinesKitchenFolder + "TableBoozeDispenser.prefab",
                "Decorative-only static prop with no reagent/dispenser machine component yet."),
            new ExcludedFurnitureVariant("RoundLock", LockersFolder + "RoundLock.prefab",
                "Sub-model lock attachment on secure lockers, not a standalone placeable furniture tile."),
        };

        /// <summary>Expands all declarative <see cref="Families"/> into standard <see cref="AssemblyStepRule"/> entries.</summary>
        public static List<AssemblyStepRule> ExpandSteps()
        {
            List<AssemblyStepRule> steps = new();
            for (int f = 0; f < Families.Count; f++)
            {
                FurnitureFamilySpec family = Families[f];
                int priority = family.BaseBuildPriority;
                for (int v = 0; v < family.Variants.Count; v++)
                {
                    FurnitureVariantSpec variant = family.Variants[v];
                    if (!variant.DeconstructOnly)
                    {
                        steps.Add(new AssemblyStepRule
                        {
                            GenericName = family.BuildIdPrefix + variant.IdSuffix,
                            Verb = variant.DisplayName,
                            FromNode = AssemblyNodes.ClearFloor,
                            Requirement = AssemblyRequirementKind.Item,
                            ItemAssetName = family.BuildMaterial,
                            Count = variant.BuildCountOverride ?? family.BuildCount,
                            Seconds = family.BuildSeconds,
                            Outcome = AssemblyOutcomeKind.PlaceTile,
                            ResultAssetName = variant.AssetName,
                            Layer = TileLayer.FurnitureBase,
                            Priority = priority--,
                            Facing = AssemblyFacing.TowardBuilder,
                            CategoryPath = variant.CategoryOverride ?? family.CategoryPath,
                        });
                    }

                    steps.Add(new AssemblyStepRule
                    {
                        GenericName = family.DismantleIdPrefix + variant.IdSuffix,
                        Verb = family.DismantleVerb,
                        FromNode = variant.AssetName,
                        Requirement = AssemblyRequirementKind.Tool,
                        Tool = family.DismantleTool,
                        Seconds = variant.DismantleSecondsOverride ?? family.DismantleSeconds,
                        Outcome = AssemblyOutcomeKind.RemoveTile,
                        Layer = TileLayer.FurnitureBase,
                        ReturnAssetName = variant.ReturnMaterialOverride ?? family.ReturnMaterial,
                        ReturnCount = variant.ReturnCountOverride ?? family.ReturnCount,
                        RequiresOpen = family.RequiresOpen,
                        RequiresUnlocked = family.RequiresUnlocked,
                        RequiresEmptyStorage = family.RequiresEmptyStorage,
                        RequiresUnanchored = family.RequiresUnanchored,
                        UsesWorkCue = family.UsesWorkCue,
                        Priority = 36,
                    });
                }
            }

            return steps;
        }

        /// <summary>Every deconstruct-only furniture node (entry root for graph reachability).</summary>
        public static IEnumerable<string> DeconstructOnlyNodes()
        {
            foreach (FurnitureFamilySpec family in Families)
            {
                foreach (FurnitureVariantSpec variant in family.Variants)
                {
                    if (variant.DeconstructOnly)
                    {
                        yield return variant.AssetName;
                    }
                }
            }
        }

        private static Dictionary<string, FurnitureFamilySpec> FamilyByAsset;

        /// <summary>Resolves the declarative <see cref="FurnitureFamilySpec"/> owning <paramref name="assetName"/>.</summary>
        public static bool TryGetFamily(string assetName, out FurnitureFamilySpec family)
        {
            if (string.IsNullOrEmpty(assetName))
            {
                family = null;
                return false;
            }

            if (FamilyByAsset == null)
            {
                Dictionary<string, FurnitureFamilySpec> map = new(StringComparer.Ordinal);
                for (int f = 0; f < Families.Count; f++)
                {
                    FurnitureFamilySpec spec = Families[f];
                    for (int v = 0; v < spec.Variants.Count; v++)
                    {
                        map[spec.Variants[v].AssetName] = spec;
                    }
                }

                FamilyByAsset = map;
            }

            return FamilyByAsset.TryGetValue(assetName, out family);
        }
    }
}
