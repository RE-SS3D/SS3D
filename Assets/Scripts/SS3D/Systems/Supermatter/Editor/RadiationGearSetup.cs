#if UNITY_EDITOR
using System;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Supermatter.Editor
{
    /// <summary>
    /// Tier-B recipe for the engine's radiation gear (plan <c>prefab-recipes</c>, armor.md §3, §8): the geiger counter
    /// and the ash pile from SS3D-Art (Tools/export_item_meshes.py), radiation protection on the suit and hood that
    /// <see cref="ClothingImportSetup"/> builds, and the radiation closet: a locker that packs one geiger, one suit and one
    /// hood (/tg/ <c>closets/utility_closets.dm</c>). Run by <see cref="SupermatterContentPrefabRecipes"/> after the
    /// clothing import. Idempotent.
    /// </summary>
    public static class RadiationGearSetup
    {
        public const string GeigerName = "GeigerCounter";
        public const string AshName = "AshPile";
        public const string ClosetName = "RadiationCloset";
        public const string SuitName = "RadiationSuit";
        public const string HoodName = "RadiationHood";

        private const string Items = "Assets/Content/WorldObjects/Items/";
        private const string GeigerPath = Items + "Functional/Tools/Engineering/GeigerCounter.prefab";
        private const string AshPath = Items + "Cosmetic/Debris/AshPile.prefab";
        private const string ClothingFolder = Items + "Clothing/";
        private const string LockerTemplate = "Assets/Content/WorldObjects/Furniture/Storage/Lockers/Locker.prefab";
        private const string ClosetPath = "Assets/Content/WorldObjects/Furniture/Storage/Lockers/RadiationCloset.prefab";
        private const string LockerTile = "Assets/Content/Data/TileMap/Resources/Furniture/Storage/Lockers/Locker.asset";
        private const string ClosetTile = "Assets/Content/Data/TileMap/Resources/Furniture/Storage/Lockers/RadiationCloset.asset";
        private const string ItemsDatabase = "Assets/Content/Data/Databases/Items.asset";
        private const string ReferenceFolder = "Assets/Content/Data/ObjectAssetReferences/";
        private const string ExamineItems = "Assets/Content/Data/Examine/String/Items/";
        private const string ExamineFurniture = "Assets/Content/Data/Examine/String/Furniture/Storage/";
        private const string MapItems = "Assets/Content/Data/TileMap/Resources/Items/";
        private const string GeigerArt = "Assets/Art/Models/Items/Functional/Tools/Engineering/";
        private const string AshArt = "Assets/Art/Models/Items/Cosmetic/Debris/";
        private const string GeigerSounds = "Assets/Art/Sound/Items/Tools/GeigerCounter/";
        private const string MultitoolTemplate = Items + "Functional/Tools/Engineering/Multitool.prefab";

        private static readonly string[] GeigerLevels = { "Low", "Med", "High", "Ext" };

        public static void SetupAll()
        {
            BuildGeiger();
            BuildAsh();
            Protect(SuitName, BodyZoneMask.Chest | BodyZoneMask.Groin | BodyZoneMask.LeftArm | BodyZoneMask.RightArm
                | BodyZoneMask.LeftLeg | BodyZoneMask.RightLeg);
            Protect(HoodName, BodyZoneMask.Head);
            BuildCloset();
            DB.SaveAssets();
        }

        private static void BuildGeiger()
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(GeigerArt + GeigerName + ".fbx", GeigerName, GeigerArt + GeigerName + "Mesh.asset", true,
                out _, out Material[] source);
            bool existed = DB.LoadAssetAtPath<GameObject>(GeigerPath) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(MedicalItemPrefabSetup.HealthScannerPath, GeigerPath, GeigerName);
            Quaternion gripRotation = DB.LoadAssetAtPath<GameObject>(MedicalItemPrefabSetup.HealthScannerPath)
                .GetComponent<Item>().AttachmentPoint.localRotation;
            GameObject root = PrefabUtility.LoadPrefabContents(GeigerPath);
            try
            {
                root.name = GeigerName;
                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(source), "Attachment", "Clicks");
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                SetItem(root, existed, reference, "Geiger Counter", "Functional/Tools/Engineering/" + GeigerName, grip, gripRotation,
                    new Vector3(0f, 0f, 0f), restsUpright: true);

                if (root.TryGetComponent(out HealthScannerInterfaceController scanner))
                    Object.DestroyImmediate(scanner, true);

                Transform clicks = ImportedItemPrefab.EnsureChild(root, "Clicks");
                AudioSource source3D = clicks.TryGetComponent(out AudioSource found) ? found : clicks.gameObject.AddComponent<AudioSource>();
                source3D.playOnAwake = false;
                source3D.spatialBlend = 1f;
                source3D.rolloffMode = AudioRolloffMode.Linear;
                source3D.minDistance = 1f;
                source3D.maxDistance = 8f;
                // /tg/ looping_sound/geiger plays at volume 25.
                source3D.volume = 0.25f;

                SerializedObject geiger = new(root.TryGetComponent(out GeigerCounter existing) ? existing : root.AddComponent<GeigerCounter>());
                geiger.FindProperty("_clicks").objectReferenceValue = source3D;
                SerializedProperty samples = geiger.FindProperty("_samples");
                samples.arraySize = GeigerLevels.Length * GeigerCounterModel.SamplesPerLevel;
                for (int level = 0; level < GeigerLevels.Length; level++)
                {
                    for (int i = 0; i < GeigerCounterModel.SamplesPerLevel; i++)
                    {
                        string path = GeigerSounds + "Geiger" + GeigerLevels[level] + (i + 1) + ".ogg";
                        samples.GetArrayElementAtIndex(level * GeigerCounterModel.SamplesPerLevel + i).objectReferenceValue =
                            Require(DB.LoadAssetAtPath<AudioClip>(path), path);
                    }
                }

                geiger.ApplyModifiedPropertiesWithoutUndo();
                ImportedItemPrefab.WireExamine(root, "items.tools.geiger_counter", ExamineItems + "Functional/Tools/Engineering/GeigerCounter.asset",
                    "Geiger Counter", "A handheld device used for detecting and measuring radiation pulses.");
                PrefabUtility.SaveAsPrefabAsset(root, GeigerPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, GeigerPath, GeigerName, MapItems + "Functional/Tools");
        }

        /// <summary>What a body leaves when the crystal dusts it (health.md §4); <c>HumanDusting.AshItemId</c> is its generated id.</summary>
        private static void BuildAsh()
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(AshArt + AshName + ".fbx", AshName, AshArt + AshName + "Mesh.asset", true,
                out _, out Material[] source);
            bool existed = DB.LoadAssetAtPath<GameObject>(AshPath) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(MultitoolTemplate, AshPath, AshName);
            Quaternion gripRotation = DB.LoadAssetAtPath<GameObject>(MultitoolTemplate).GetComponent<Item>().AttachmentPoint.localRotation;
            GameObject root = PrefabUtility.LoadPrefabContents(AshPath);
            try
            {
                root.name = AshName;
                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(source), "Attachment");
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                if (root.transform.Find("AttachmentPointAlt") is Transform alt)
                    Object.DestroyImmediate(alt.gameObject);
                // Ash lands without a sound (AudioContentPrefabRecipes lists it silent); the multitool's clank goes.
                if (root.TryGetComponent(out SS3D.Systems.Audio.NoisyCollision noisy))
                    Object.DestroyImmediate(noisy, true);
                SetItem(root, existed, reference, "Ashes", "Cosmetic/Debris/" + AshName, grip, gripRotation, Vector3.zero, restsUpright: true);
                ImportedItemPrefab.WireExamine(root, "items.cosmetic.ash_pile", ExamineItems + "Cosmetic/Debris/AshPile.asset",
                    "Ashes", "Ashes to ashes, dust to dust, and into space.");
                PrefabUtility.SaveAsPrefabAsset(root, AshPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, AshPath, AshName, MapItems + "Cosmetic");
        }

        private static void SetItem(GameObject root, bool existed, ObjectAssetReference reference, string displayName, string tablePath,
            Transform grip, Quaternion gripRotation, Vector3 rest, bool restsUpright)
        {
            Item item = root.GetComponent<Item>();
            if (!existed)
            {
                grip.localPosition = Vector3.zero;
                grip.localRotation = gripRotation;
                ImportedItemPrefab.SetItem(root, reference, displayName, ItemSizeWeightTable.WeightOf(tablePath), grip, rest, restsUpright, null);
            }
            else
            {
                // A rebuild keeps the poses set in the Item Pose Editor.
                SerializedObject saved = new(item);
                Vector3 savedRest = saved.FindProperty("_restRotation").vector3Value;
                bool upright = saved.FindProperty("_restsUpright").boolValue;
                Vector3? icon = saved.FindProperty("_overrideIconRotation").boolValue ? saved.FindProperty("_iconRotation").vector3Value : null;
                ImportedItemPrefab.SetItem(root, reference, displayName, ItemSizeWeightTable.WeightOf(tablePath), grip, savedRest, upright, icon);
            }

            SerializedObject size = new(item);
            size.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.SizeOf(tablePath);
            size.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Protect(string garment, BodyZoneMask covers)
        {
            string path = ClothingFolder + garment + ".prefab";
            Require(DB.LoadAssetAtPath<GameObject>(path), path + "; run ClothingImportSetup.SetupAll first");
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                RadiationProtection protection = root.TryGetComponent(out RadiationProtection found) ? found : root.AddComponent<RadiationProtection>();
                protection.Covers = covers;
                SerializedObject size = new(root.GetComponent<Item>());
                size.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.SizeOf("Clothing/" + garment);
                size.FindProperty("_weight").floatValue = ItemSizeWeightTable.WeightOf("Clothing/" + garment);
                size.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static T Require<T>(T asset, string what) where T : Object =>
            asset != null ? asset : throw new InvalidOperationException("Missing " + what);

        private static void BuildCloset()
        {
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(LockerTemplate, ClosetPath, ClosetName);
            GameObject root = PrefabUtility.LoadPrefabContents(ClosetPath);
            try
            {
                root.name = ClosetName;
                AttachedContainer container = root.transform.Find("Storage").GetComponent<AttachedContainer>();
                SerializedObject settings = new(container);
                // It packs itself when spawned, so a saved station mustn't pack it again.
                settings.FindProperty("_saveContents").boolValue = false;
                settings.ApplyModifiedPropertiesWithoutUndo();

                ContainerStartingContents starting = root.TryGetComponent(out ContainerStartingContents found)
                    ? found
                    : root.AddComponent<ContainerStartingContents>();
                SerializedObject packed = new(starting);
                packed.FindProperty("_container").objectReferenceValue = container;
                string[] contents = { GeigerName, SuitName, HoodName };
                SerializedProperty items = packed.FindProperty("_items");
                items.arraySize = contents.Length;
                for (int i = 0; i < contents.Length; i++)
                {
                    items.GetArrayElementAtIndex(i).objectReferenceValue =
                        Require(DB.LoadAssetAtPath<ObjectAssetReference>(ReferenceFolder + contents[i] + ".asset"), "reference " + contents[i]);
                }

                packed.ApplyModifiedPropertiesWithoutUndo();
                ImportedItemPrefab.WireExamine(root, "furniture.storage.radiation_closet", ExamineFurniture + "RadiationCloset.asset",
                    "Radiation Suit Closet", "A locker with a radiation suit, a hood and a geiger counter. The trefoil on the door says why.");

                SerializedObject placed = new(root.GetComponent<PlacedTileObject>());
                placed.FindProperty("_asset").objectReferenceValue = null;
                placed.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, ClosetPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            SS3D.Data.AssetDatabases.AssetDatabase database = DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>(ItemsDatabase);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, database.AssetGroup).address = ClosetName;
            database.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(ClosetPath);
            EditorUtility.SetDirty(database);

            TileObjectSo template = DB.LoadAssetAtPath<TileObjectSo>(LockerTile);
            TileObjectSo tile = ImportedItemPrefab.EnsureAsset<TileObjectSo>(ClosetTile);
            EditorUtility.CopySerialized(template, tile);
            tile.name = ClosetName;
            tile.PrefabAsset = reference;
            EditorUtility.SetDirty(tile);
        }
    }
}
#endif
