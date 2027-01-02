#if UNITY_EDITOR
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Assembly.Editor
{
    /// <summary>
    /// Tier-B recipe for assembly items:
    /// <list type="bullet">
    /// <item><c>ElectricalCable</c>: stack limit 30, starts at 30, <see cref="FixedStackWeight"/> (decision 12, 26). <c>ElectricalWire</c> untouched.</item>
    /// <item><c>SteelRod</c>: adds <see cref="ItemAssembly"/>.</item>
    /// <item><c>WiredRod</c>: new item with <see cref="ItemAssembly"/>.</item>
    /// <item><c>MakeshiftSpear</c>: new weapon with <see cref="MeleeWeaponItemExtension"/> (decision 23).</item>
    /// <item><c>Capacitor</c> &amp; <c>Manipulator</c>: new machine parts from <c>MachineParts.fbx</c>.</item>
    /// <item><c>CircuitBoard*</c>: one circuit board item per <see cref="AssemblyMachineBoards"/> row, with <see cref="AssemblyCircuitBoard"/>.</item>
    /// </list>
    /// </summary>
    public static class AssemblyItemRecipe
    {
        public const string ElectricalCablePrefab = "Assets/Content/WorldObjects/Items/Functional/Materials/ElectricalCable.prefab";
        public const string SteelSheetPrefab = "Assets/Content/WorldObjects/Items/Functional/Materials/SteelSheet.prefab";
        public const string SteelReinforcedSheetPrefab = "Assets/Content/WorldObjects/Items/Functional/Materials/SteelReinforcedSheet.prefab";
        public const string SteelRodPrefab = "Assets/Content/WorldObjects/Items/Functional/Materials/SteelRod.prefab";
        public const string GlassSheetPrefab = "Assets/Content/WorldObjects/Items/Functional/Materials/GlassSheet.prefab";
        public const string GlassReinforcedSheetPrefab = "Assets/Content/WorldObjects/Items/Functional/Materials/GlassReinforcedSheet.prefab";
        public const string WoodLogPrefab = "Assets/Content/WorldObjects/Items/Functional/Materials/WoodLog.prefab";
        public const string WoodPlankPrefab = "Assets/Content/WorldObjects/Items/Functional/Materials/WoodPlank.prefab";
        public const string WiredRodPrefab = "Assets/Content/WorldObjects/Items/Functional/Materials/WiredRod.prefab";
        public const string MakeshiftSpearPrefab = "Assets/Content/WorldObjects/Items/Weapons/MakeshiftSpear.prefab";
        public const string MicroLaserPrefab = "Assets/Content/WorldObjects/Items/Functional/Parts/MachineParts/MicroLaser.prefab";
        public const string CapacitorPrefab = "Assets/Content/WorldObjects/Items/Functional/Parts/MachineParts/Capacitor.prefab";
        public const string ManipulatorPrefab = "Assets/Content/WorldObjects/Items/Functional/Parts/MachineParts/Manipulator.prefab";

        internal const string CircuitBoardsFolder = "Assets/Content/WorldObjects/Items/Functional/Parts/CircuitBoards/";

        /// <summary>
        /// The item side of every machine board, keyed by board: its display name, examine keys and meshes. The boards
        /// themselves come from <see cref="AssemblyMachineBoards.All"/>, which <see cref="SetupBoards"/> walks, so a board
        /// missing here is reported, and <c>AssemblyGraphTests</c> holds the two tables to the same boards.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, (string Name, string NameKey, string DescKey, string[] Meshes)> BoardItems =
            new Dictionary<string, (string, string, string, string[])>
            {
                [AssemblyNames.CellChargerBoard] = (AssemblyExamineKeys.CellChargerBoardName, AssemblyExamineKeys.CellChargerBoardNameKey,
                    AssemblyExamineKeys.CellChargerBoardDescKey, new string[] { "PowerMod", "Stdmod", "Motherboard" }),
                [AssemblyNames.MicrowaveBoard] = (AssemblyExamineKeys.MicrowaveBoardName, AssemblyExamineKeys.MicrowaveBoardNameKey,
                    AssemblyExamineKeys.MicrowaveBoardDescKey, new string[] { "Stdmod", "Motherboard", "BlankMod" }),
                [AssemblyNames.JukeboxBoard] = (AssemblyExamineKeys.JukeboxBoardName, AssemblyExamineKeys.JukeboxBoardNameKey,
                    AssemblyExamineKeys.JukeboxBoardDescKey, new string[] { "ClockMod", "Stdmod", "BlankMod", "Motherboard" }),
                [AssemblyNames.PacManGeneratorBoard] = (AssemblyExamineKeys.PacManGeneratorBoardName, AssemblyExamineKeys.PacManGeneratorBoardNameKey,
                    AssemblyExamineKeys.PacManGeneratorBoardDescKey, new string[] { "CpuAdvanced", "PowerMod", "Motherboard" }),
                [AssemblyNames.CargoPadBoard] = (AssemblyExamineKeys.CargoPadBoardName, AssemblyExamineKeys.CargoPadBoardNameKey,
                    AssemblyExamineKeys.CargoPadBoardDescKey, new string[] { "McController", "CardMod", "BlankMod", "Motherboard" }),
                [AssemblyNames.EmitterBoard] = (AssemblyExamineKeys.EmitterBoardName, AssemblyExamineKeys.EmitterBoardNameKey,
                    AssemblyExamineKeys.EmitterBoardDescKey, new string[] { "PowerMod", "Stdmod", "Motherboard" }),
                [AssemblyNames.SmesBoard] = (AssemblyExamineKeys.SmesBoardName, AssemblyExamineKeys.SmesBoardNameKey,
                    AssemblyExamineKeys.SmesBoardDescKey, new string[] { "PowerMod", "Motherboard" }),
                [AssemblyNames.TeslaCoilBoard] = (AssemblyExamineKeys.TeslaCoilBoardName, AssemblyExamineKeys.TeslaCoilBoardNameKey,
                    AssemblyExamineKeys.TeslaCoilBoardDescKey, new string[] { "PowerMod", "BlankMod", "Motherboard" }),
                [AssemblyNames.GroundingRodBoard] = (AssemblyExamineKeys.GroundingRodBoardName, AssemblyExamineKeys.GroundingRodBoardNameKey,
                    AssemblyExamineKeys.GroundingRodBoardDescKey, new string[] { "BlankMod", "PowerMod", "Motherboard" }),
                [AssemblyNames.GibberBoard] = (AssemblyExamineKeys.GibberBoardName, AssemblyExamineKeys.GibberBoardNameKey,
                    AssemblyExamineKeys.GibberBoardDescKey, new string[] { "Stdmod", "Motherboard" }),
                [AssemblyNames.BlenderBoard] = (AssemblyExamineKeys.BlenderBoardName, AssemblyExamineKeys.BlenderBoardNameKey,
                    AssemblyExamineKeys.BlenderBoardDescKey, new string[] { "Stdmod", "BlankMod", "Motherboard" }),
                [AssemblyNames.BoozeDispenserBoard] = (AssemblyExamineKeys.BoozeDispenserBoardName, AssemblyExamineKeys.BoozeDispenserBoardNameKey,
                    AssemblyExamineKeys.BoozeDispenserBoardDescKey, new string[] { "Stdmod", "CardMod", "Motherboard" }),
                [AssemblyNames.SodaDispenserBoard] = (AssemblyExamineKeys.SodaDispenserBoardName, AssemblyExamineKeys.SodaDispenserBoardNameKey,
                    AssemblyExamineKeys.SodaDispenserBoardDescKey, new string[] { "Stdmod", "CardMod", "Motherboard" }),
                [AssemblyNames.ChemicalDispenserBoard] = (AssemblyExamineKeys.ChemicalDispenserBoardName, AssemblyExamineKeys.ChemicalDispenserBoardNameKey,
                    AssemblyExamineKeys.ChemicalDispenserBoardDescKey, new string[] { "Cpu", "Stdmod", "Motherboard" }),
                [AssemblyNames.ChemicalHeaterBoard] = (AssemblyExamineKeys.ChemicalHeaterBoardName, AssemblyExamineKeys.ChemicalHeaterBoardNameKey,
                    AssemblyExamineKeys.ChemicalHeaterBoardDescKey, new string[] { "Stdmod", "CardMod", "Motherboard" }),
                [AssemblyNames.ChemMasterBoard] = (AssemblyExamineKeys.ChemMasterBoardName, AssemblyExamineKeys.ChemMasterBoardNameKey,
                    AssemblyExamineKeys.ChemMasterBoardDescKey, new string[] { "Cpu", "Stdmod", "Motherboard" }),
                [AssemblyNames.BountyPadBoard] = (AssemblyExamineKeys.BountyPadBoardName, AssemblyExamineKeys.BountyPadBoardNameKey,
                    AssemblyExamineKeys.BountyPadBoardDescKey, new string[] { "McController", "CardMod", "BlankMod", "Motherboard" }),
                [AssemblyNames.PhotocopierBoard] = (AssemblyExamineKeys.PhotocopierBoardName, AssemblyExamineKeys.PhotocopierBoardNameKey,
                    AssemblyExamineKeys.PhotocopierBoardDescKey, new string[] { "Cpu", "CardMod", "Motherboard" }),
                [AssemblyNames.CryotubeBoard] = (AssemblyExamineKeys.CryotubeBoardName, AssemblyExamineKeys.CryotubeBoardNameKey,
                    AssemblyExamineKeys.CryotubeBoardDescKey, new string[] { "CpuAdvanced", "Cpu", "Motherboard" }),
                [AssemblyNames.SleeperBoard] = (AssemblyExamineKeys.SleeperBoardName, AssemblyExamineKeys.SleeperBoardNameKey,
                    AssemblyExamineKeys.SleeperBoardDescKey, new string[] { "Cpu", "Stdmod", "Motherboard" }),
            };

        internal const string MachinePartsFbx = "Assets/Art/Models/Items/Functional/Parts/MachineParts.fbx";
        private const string SpearFbx = "Assets/Art/Models/Items/Functional/Materials/SteelRod&MakeshiftSpears.fbx";
        private const string CircuitBoardsFbx = "Assets/Art/Models/Items/Functional/Parts/CircuitBoards.fbx";

        private const string SteelRodExamine = "Assets/Content/Data/Examine/String/Items/Functional/Materials/SteelRod.asset";
        internal const string MicroLaserExamine = "Assets/Content/Data/Examine/String/Items/Functional/Parts/MachineParts/MicroLaser.asset";

        private const string MaterialsTileFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Materials/";
        private const string MachinePartsTileFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Parts/MachineParts/";
        private const string CircuitBoardsTileFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Parts/CircuitBoards/";
        private const string WeaponsTileFolder = "Assets/Content/Data/TileMap/Resources/Items/Weapons/";

        private const string MaterialsExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Materials/";
        private const string MachinePartsExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Parts/MachineParts/";
        private const string CircuitBoardsExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Parts/CircuitBoards/";
        private const string WeaponsExamineFolder = "Assets/Content/Data/Examine/String/Items/Weapons/";

        public const int CableMaxStack = 30;
        public const int CableInitialStack = 30;

        public static int SetupAll()
        {
            int updated = 0;
            updated += SetupElectricalCable();
            updated += SetupCraftableMaterial(SteelSheetPrefab, maxStack: 50, initialStack: 10, attachItemAssembly: true);
            updated += SetupCraftableMaterial(SteelRodPrefab, maxStack: 50, initialStack: 1, attachItemAssembly: true);
            updated += SetupCraftableMaterial(GlassSheetPrefab, maxStack: 50, initialStack: 20, attachItemAssembly: true);
            updated += SetupCraftableMaterial(GlassReinforcedSheetPrefab, maxStack: 50, initialStack: 1, attachItemAssembly: false);
            updated += SetupCraftableMaterial(SteelReinforcedSheetPrefab, maxStack: 50, initialStack: 1, attachItemAssembly: false);
            updated += SetupCraftableMaterial(WoodLogPrefab, maxStack: 1, initialStack: 1, attachItemAssembly: true);
            updated += SetupCraftableMaterial(WoodPlankPrefab, maxStack: 50, initialStack: 1, attachItemAssembly: true);
            updated += SetupMachinePart(CapacitorPrefab, AssemblyNames.Capacitor, AssemblyExamineKeys.CapacitorName,
                AssemblyExamineKeys.CapacitorNameKey, AssemblyExamineKeys.CapacitorDescKey, "Capacitor");
            updated += SetupMachinePart(ManipulatorPrefab, AssemblyNames.Manipulator, AssemblyExamineKeys.ManipulatorName,
                AssemblyExamineKeys.ManipulatorNameKey, AssemblyExamineKeys.ManipulatorDescKey, "MicroManipulator");
            updated += SetupWiredRod();
            updated += SetupMakeshiftSpear();
            updated += SetupBoards();

            DB.SaveAssets();
            return updated;
        }

        private static int SetupBoards()
        {
            int updated = 0;
            foreach (AssemblyBoardRecipe board in AssemblyMachineBoards.All)
            {
                if (!BoardItems.TryGetValue(board.BoardAssetName, out (string Name, string NameKey, string DescKey, string[] Meshes) item))
                {
                    Debug.LogError($"[AssemblyItemRecipe] {board.BoardAssetName} has no entry in BoardItems: add its name, keys and meshes");
                    continue;
                }

                updated += SetupBoard(CircuitBoardsFolder + board.BoardAssetName + ".prefab", board.BoardAssetName, item.Name,
                    item.NameKey, item.DescKey, item.Meshes);
            }

            return updated;
        }

        private static int SetupElectricalCable()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ElectricalCablePrefab);
            if (root == null)
            {
                Debug.LogError($"[AssemblyItemRecipe] Missing {ElectricalCablePrefab}");
                return 0;
            }

            try
            {
                if (!root.TryGetComponent(out Item item))
                {
                    Debug.LogError($"[AssemblyItemRecipe] No Item on {ElectricalCablePrefab}");
                    return 0;
                }

                SerializedObject so = new(item);
                so.FindProperty("_maxStackSize").intValue = CableMaxStack;
                so.FindProperty("_initialStackCount").intValue = CableInitialStack;
                so.ApplyModifiedPropertiesWithoutUndo();

                AssemblyPrefabHelper.GetOrAdd<FixedStackWeight>(root);
                PrefabUtility.SaveAsPrefabAsset(root, ElectricalCablePrefab);
                return 1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static int SetupCraftableMaterial(string prefabPath, int maxStack, int initialStack, bool attachItemAssembly)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null)
            {
                Debug.LogError($"[AssemblyItemRecipe] Missing {prefabPath}");
                return 0;
            }

            try
            {
                if (root.TryGetComponent(out Item item))
                {
                    SerializedObject so = new(item);
                    so.FindProperty("_maxStackSize").intValue = maxStack;
                    so.FindProperty("_initialStackCount").intValue = initialStack;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                if (attachItemAssembly)
                {
                    AssemblyPrefabHelper.GetOrAdd<ItemAssembly>(root);
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return 1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        internal static int SetupMachinePart(string prefabPath, string assetName, string displayName,
            string nameKey, string descKey, string meshName)
        {
            AssemblyPrefabHelper.EnsureCopiedPrefab(MicroLaserPrefab, prefabPath);
            ItemObjectSo itemSo = AssemblyPrefabHelper.RegisterItemSo(
                prefabPath, assetName, MachinePartsTileFolder + assetName + ".asset");
            ExamineData examine = AssemblyPrefabHelper.EnsureExamineData(
                MicroLaserExamine,
                MachinePartsExamineFolder + assetName + ".asset",
                nameKey,
                descKey);

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null)
            {
                return 0;
            }

            try
            {
                root.name = assetName;
                ApplyItemBasics(root, itemSo.PrefabAsset, displayName, examine,
                    "Functional/Parts/MachineParts/" + assetName, ItemCollisionMaterial.Metal);

                if (AssemblyPrefabHelper.TryFindMeshInModel(MachinePartsFbx, new string[] { meshName }, out Mesh mesh, out Material[] mats))
                {
                    AssemblyPrefabHelper.ApplyMeshToPrefab(root, mesh, mats);
                    CenterAttachmentPoint(root, mesh.bounds.center);
                }
                else
                {
                    Debug.LogWarning($"[AssemblyItemRecipe] Could not find {meshName} mesh in {MachinePartsFbx}; keeping template mesh.");
                }

                RebuildNetwork(root);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return 1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static int SetupWiredRod()
        {
            AssemblyPrefabHelper.EnsureCopiedPrefab(SteelRodPrefab, WiredRodPrefab);
            ItemObjectSo itemSo = AssemblyPrefabHelper.RegisterItemSo(
                WiredRodPrefab, AssemblyNames.WiredRod, MaterialsTileFolder + AssemblyNames.WiredRod + ".asset");
            ExamineData examine = AssemblyPrefabHelper.EnsureExamineData(
                SteelRodExamine,
                MaterialsExamineFolder + AssemblyNames.WiredRod + ".asset",
                AssemblyExamineKeys.WiredRodNameKey,
                AssemblyExamineKeys.WiredRodDescKey);

            GameObject root = PrefabUtility.LoadPrefabContents(WiredRodPrefab);
            if (root == null)
            {
                return 0;
            }

            try
            {
                root.name = AssemblyNames.WiredRod;
                ApplyItemBasics(root, itemSo.PrefabAsset, AssemblyExamineKeys.WiredRodName, examine,
                    "Functional/Materials/WiredRod", ItemCollisionMaterial.Metal);
                AssemblyPrefabHelper.GetOrAdd<ItemAssembly>(root);

                if (AssemblyPrefabHelper.TryFindMeshInModel(SpearFbx, new string[] { "SteelRod&Wire", "WiredRod", "Wired" }, out Mesh mesh, out Material[] mats))
                {
                    AssemblyPrefabHelper.ApplyMeshToPrefab(root, mesh, mats);
                }

                RebuildNetwork(root);
                PrefabUtility.SaveAsPrefabAsset(root, WiredRodPrefab);
                return 1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static int SetupMakeshiftSpear()
        {
            AssemblyPrefabHelper.EnsureCopiedPrefab(SteelRodPrefab, MakeshiftSpearPrefab);
            ItemObjectSo itemSo = AssemblyPrefabHelper.RegisterItemSo(
                MakeshiftSpearPrefab, AssemblyNames.MakeshiftSpear, WeaponsTileFolder + AssemblyNames.MakeshiftSpear + ".asset");
            ExamineData examine = AssemblyPrefabHelper.EnsureExamineData(
                SteelRodExamine,
                WeaponsExamineFolder + AssemblyNames.MakeshiftSpear + ".asset",
                AssemblyExamineKeys.MakeshiftSpearNameKey,
                AssemblyExamineKeys.MakeshiftSpearDescKey);

            GameObject root = PrefabUtility.LoadPrefabContents(MakeshiftSpearPrefab);
            if (root == null)
            {
                return 0;
            }

            try
            {
                root.name = AssemblyNames.MakeshiftSpear;
                ApplyItemBasics(root, itemSo.PrefabAsset, AssemblyExamineKeys.MakeshiftSpearName, examine,
                    "Weapons/MakeshiftSpear", ItemCollisionMaterial.Metal);

                if (root.TryGetComponent(out ItemAssembly assembly))
                {
                    Object.DestroyImmediate(assembly);
                }

                if (AssemblyPrefabHelper.TryFindMeshInModel(SpearFbx, new string[] { "MakeshiftSpear", "GlassSpear", "Spear" }, out Mesh mesh, out Material[] mats))
                {
                    AssemblyPrefabHelper.ApplyMeshToPrefab(root, mesh, mats);
                }
                else
                {
                    Debug.LogWarning($"[AssemblyItemRecipe] Could not find spear mesh in {SpearFbx}; keeping template mesh.");
                }

                MeleeWeaponItemExtension melee = AssemblyPrefabHelper.GetOrAdd<MeleeWeaponItemExtension>(root);
                ApplyMeleeProfile(melee, MeleeWeaponProfile.MakeshiftSpear);

                RebuildNetwork(root);
                PrefabUtility.SaveAsPrefabAsset(root, MakeshiftSpearPrefab);
                return 1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        public static int SetupBoard(string prefabPath, string assetName, string displayName,
            string nameKey, string descKey, string[] meshCandidates)
        {
            AssemblyPrefabHelper.EnsureCopiedPrefab(MicroLaserPrefab, prefabPath);
            ItemObjectSo itemSo = AssemblyPrefabHelper.RegisterItemSo(
                prefabPath, assetName, CircuitBoardsTileFolder + assetName + ".asset");
            ExamineData examine = AssemblyPrefabHelper.EnsureExamineData(
                MicroLaserExamine,
                CircuitBoardsExamineFolder + assetName + ".asset",
                nameKey,
                descKey);

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null)
            {
                return 0;
            }

            try
            {
                root.name = assetName;
                ApplyItemBasics(root, itemSo.PrefabAsset, displayName, examine,
                    "Functional/Parts/CircuitBoards/" + assetName, ItemCollisionMaterial.Plastic);

                // The template is a micro laser; a board isn't one.
                if (root.TryGetComponent(out SS3D.Systems.Inventory.Containers.StockPart templatePart))
                {
                    Object.DestroyImmediate(templatePart);
                }

                AssemblyCircuitBoard board = AssemblyPrefabHelper.GetOrAdd<AssemblyCircuitBoard>(root);
                SerializedObject boardSo = new(board);
                boardSo.FindProperty("_boardAssetName").stringValue = assetName;
                boardSo.ApplyModifiedPropertiesWithoutUndo();

                if (AssemblyPrefabHelper.TryFindMeshInModel(CircuitBoardsFbx, meshCandidates, out Mesh mesh, out Material[] mats))
                {
                    AssemblyPrefabHelper.ApplyMeshToPrefab(root, mesh, mats);
                    CenterAttachmentPoint(root, mesh.bounds.center);
                }
                else
                {
                    Debug.LogWarning($"[AssemblyItemRecipe] {CircuitBoardsFbx} not imported yet or no matching mesh for {assetName}; keeping template mesh.");
                }

                // Circuit boards lie flat on Y at rotation 0, unlike the upright MicroLaser template.
                if (root.TryGetComponent(out Item boardItem))
                {
                    SerializedObject itemSo2 = new(boardItem);
                    itemSo2.FindProperty("_restsUpright").boolValue = false;
                    itemSo2.FindProperty("_restRotation").vector3Value = Vector3.zero;
                    itemSo2.ApplyModifiedPropertiesWithoutUndo();
                }

                RebuildNetwork(root);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return 1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        internal static void ApplyItemBasics(GameObject root, SS3D.Data.AssetDatabases.ObjectAssetReference reference,
            string displayName, ExamineData examine, string tablePath, ItemCollisionMaterial collisionMaterial)
        {
            if (root.TryGetComponent(out Item item))
            {
                ItemSizeWeightTable.Entry sizeWeight = ItemSizeWeightTable.Get(tablePath);
                SerializedObject so = new(item);
                so.FindProperty("_asset").objectReferenceValue = reference;
                so.FindProperty("_name").stringValue = displayName;
                so.FindProperty("_maxStackSize").intValue = 1;
                so.FindProperty("_initialStackCount").intValue = 1;
                so.FindProperty("_weight").floatValue = sizeWeight.Weight;
                so.FindProperty("_sizeClass").enumValueIndex = (int)sizeWeight.Size;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            NoisyCollision noisy = AssemblyPrefabHelper.GetOrAdd<NoisyCollision>(root);
            SerializedObject noisySo = new(noisy);
            noisySo.FindProperty("_material").enumValueIndex = (int)collisionMaterial;
            noisySo.ApplyModifiedPropertiesWithoutUndo();

            AssemblyPrefabHelper.SetSimpleExaminable(root, examine);
        }

        private static void ApplyMeleeProfile(MeleeWeaponItemExtension melee, MeleeWeaponProfile profile)
        {
            SerializedObject so = new(melee);
            SerializedProperty prop = so.FindProperty("_profile");
            prop.FindPropertyRelative("BruteDamage").floatValue = profile.BruteDamage;
            prop.FindPropertyRelative("BurnDamage").floatValue = profile.BurnDamage;
            prop.FindPropertyRelative("WindupSeconds").floatValue = profile.WindupSeconds;
            prop.FindPropertyRelative("RecoverySeconds").floatValue = profile.RecoverySeconds;
            prop.FindPropertyRelative("StaminaCost").floatValue = profile.StaminaCost;
            prop.FindPropertyRelative("BruteType").enumValueIndex = (int)profile.BruteType;
            prop.FindPropertyRelative("StructuralForce").floatValue = profile.StructuralForce;
            prop.FindPropertyRelative("StaminaDamage").floatValue = profile.StaminaDamage;
            prop.FindPropertyRelative("KnockdownSeconds").floatValue = profile.KnockdownSeconds;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void CenterAttachmentPoint(GameObject root, Vector3 localCenter)
        {
            if (root.TryGetComponent(out Item item) && item.AttachmentPoint != null)
            {
                item.AttachmentPoint.localPosition = localCenter;
            }
        }

        internal static void RebuildNetwork(GameObject root)
        {
            if (root.TryGetComponent(out NetworkObject networkObject))
            {
                NetworkPrefabBehaviours.Rebuild(networkObject);
            }
        }
    }
}
#endif
